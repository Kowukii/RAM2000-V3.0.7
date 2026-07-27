using Prism.Commands;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RAM100_PRISM_2.Services;
using Prism.Events;

namespace RAM100_PRISM_2.ViewModels
{
    internal class ManulControlViewModel : BindableBase, INotifyPropertyChanged, IDisposable, INavigationAware, Prism.Regions.IRegionMemberLifetime, RAM100_PRISM_2.Utils.IEmergencyStoppable
    {
        // 常量字段
        const short moterType = 3;
        const float freqMin = 50;
        const float freqMax = 70;
        const float powerMin = 0;
        const float powerMax = 1000;
        const int COIL_TORQUE_TEST = 8;
        const int RW_REG_TQ_TEST_CUR = 42;
        const int RW_REG_TQ_TEST_DELAY = 43;
        const byte driverAddr = 1;
        const bool renderChat = true;
        const bool recordData = true;

        // 服务依赖
        private readonly IMotorControlService _motorService;
        private readonly ILogService _logger;
        private readonly IDialogService _dialogService;
        private readonly IEventAggregator _eventAggregator; // added
        private Prism.Events.SubscriptionToken _emergencySubToken;
        private bool _isEmergencySubscribed = false;
        private readonly Guid _instanceId = Guid.NewGuid();

        // 私有字段
        private TcpListener tcpListener;
        private TcpClient clientSocket;
        private NetworkStream networkStream;
        private static object lockObject = new object();
        private long captureIndex = 0;
        private double currentValue = 0;
        private byte[] recvDataBuf = new byte[1032];

        private readonly List<KeyValuePair<DateTime, double>> dataList = new List<KeyValuePair<DateTime, double>>();
        private readonly List<string> logBuffer = new List<string>();
        private readonly object _logBufferLock = new object();
        private DateTime lastCaptureTime;
        private string logName;
        private volatile bool plotEnable = false;
        private volatile bool isAcquisitionRunning = false;
        private DateTime _lastUIUpdate = DateTime.MinValue;

        // 定时器
        private System.Windows.Threading.DispatcherTimer updateTimeTimer;
        private System.Windows.Threading.DispatcherTimer updateValueTimer;


        // 强度相关属性
        private double _currentIntensity = 0.05;
        private double _targetIntensity = 0.05;
        private double _intensityStep = 0.01; // 强度补偿步长


        // 频率相关属性
        private double _currentFrequency = 60;
        private double _targetFrequency = 60;
        private double _frequencyStep = 0.1; // 频率补偿步长

        private string _currentTime = DateTime.Now.ToString("HH:mm:ss");


        // 强度属性
        public double CurrentIntensity
        {
            get => _currentIntensity;
            set
            {
                _currentIntensity = value;
                OnPropertyChanged();
            }
        }

        public double TargetIntensity
        {
            get => _targetIntensity;
            set
            {
                _targetIntensity = Math.Round(value, 2);
                OnPropertyChanged();
            }
        }

        public double IntensityStep
        {
            get => _intensityStep;
            set
            {
                _intensityStep = value;
                OnPropertyChanged();
            }
        }


        // 频率属性
        public double CurrentFrequency
        {
            get => _currentFrequency;
            set
            {
                _currentFrequency = value;
                OnPropertyChanged();
            }
        }

        public double TargetFrequency
        {
            get => _targetFrequency;
            set
            {
                _targetFrequency = Math.Round(value, 1);
                OnPropertyChanged();
            }
        }

        public double FrequencyStep
        {
            get => _frequencyStep;
            set
            {
                _frequencyStep = value;
                OnPropertyChanged();
            }
        }

        public string CurrentTime
        {
            get => _currentTime;
            set
            {
                _currentTime = value;
                OnPropertyChanged();
            }
        }

        public double CurrentAccelerationValue
        {
            get => currentValue;
            set
            {
                currentValue = value;
                OnPropertyChanged();
            }
        }

        // 在 IsSystemRunning 属性的 setter 中通知属性更改
        public bool IsSystemRunning
        {
            get => isAcquisitionRunning;
            set
            {
                isAcquisitionRunning = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanStartSystem));
                OnPropertyChanged(nameof(CanStopSystem));
            }
        }

        // 命令
        public ICommand ApplyIntensityCommand { get; }
        public ICommand ApplyFrequencyCommand { get; }
        public ICommand IncreaseIntensityCommand { get; }
        public ICommand DecreaseIntensityCommand { get; }
        public ICommand IncreaseFrequencyCommand { get; }
        public ICommand DecreaseFrequencyCommand { get; }

        // 强度置零命令
        public ICommand ZeroIntensityCommand { get; }

        // 启动和停止命令
        public DelegateCommand StartCommand { get; }
        public DelegateCommand StopCommand { get; }

        // 在 ViewModel 中添加这两个属性
        public bool CanStartSystem => !IsSystemRunning;
        public bool CanStopSystem => IsSystemRunning;

        // 构造函数（使用 DI 注入服务）
        public ManulControlViewModel(IMotorControlService motorService, ILogService logger, IDialogService dialogService, IEventAggregator eventAggregator)
        {
            _motorService = motorService;
            _logger = logger;
            _dialogService = dialogService;
            _eventAggregator = eventAggregator;

            // Log eventAggregator presence
            EmergencyLogger.Log($"ManulControl[{_instanceId}]: constructor eventAggregator is {(_eventAggregator == null ? "NULL" : "present")}");

            // Subscribe immediately in constructor to ensure we always receive emergency events
            try
            {
                if (_eventAggregator != null && !_isEmergencySubscribed)
                {
                    _emergencySubToken = _eventAggregator.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()
                        .Subscribe(() => HandleEmergencyStop(), Prism.Events.ThreadOption.UIThread, true);
                    _isEmergencySubscribed = true;
                    EmergencyLogger.Log("ManulControl: subscribed to MotorEmergencyStopEvent in constructor (UIThread, keepAlive=true)");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl[{_instanceId}]: constructor subscribe failed: {ex.Message}");
            }

            // 初始化默认值
            CurrentIntensity = 0.02;
            TargetIntensity = 0.02;
            IntensityStep = 0.01;

            CurrentFrequency = 60.0;
            TargetFrequency = 60;
            FrequencyStep = 0.1;

            // 初始化命令
            ApplyIntensityCommand = new DelegateCommand(ApplyIntensity);
            ApplyFrequencyCommand = new DelegateCommand(ApplyFrequency);
            IncreaseIntensityCommand = new DelegateCommand(IncreaseIntensity);
            DecreaseIntensityCommand = new DelegateCommand(DecreaseIntensity);
            IncreaseFrequencyCommand = new DelegateCommand(IncreaseFrequency);
            DecreaseFrequencyCommand = new DelegateCommand(DecreaseFrequency);

            ZeroIntensityCommand = new DelegateCommand(ZeroIntensity);
            StartCommand = new DelegateCommand(StartSystem, () => !IsSystemRunning).ObservesProperty(() => IsSystemRunning);
            StopCommand = new DelegateCommand(StopSystem, () => IsSystemRunning).ObservesProperty(() => IsSystemRunning);

            // 连接电机（通过 IMotorControlService）
            if (_motorService.Connect())
            {
                _logger.Info("电机连接成功");
            }
            else
            {
                _logger.Warn("电机连接失败");
                _dialogService.ShowError("电机连接失败，请检查设备！");
            }
        }

        // 启动系统方法
        private void StartSystem()
        {
            try
            {
                if (StartMoter())
                {
                    IsSystemRunning = true;
                    plotEnable = true;
                    captureIndex = 1;

                    string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log");
                    logName = Path.Combine(logDir, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");

                    // 检查目录是否存在
                    if (!Directory.Exists(logDir))
                    {
                        Directory.CreateDirectory(logDir);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"启动失败: {ex.Message}");
                _dialogService.ShowError($"启动失败: {ex.Message}");
                IsSystemRunning = false;
            }
        }

        // 停止系统方法
        private void StopSystem()
        {
            StopMoter();
            IsSystemRunning = false;
            plotEnable = false;
            captureIndex = 0;
        }

        #region 电机控制方法（通过 IMotorControlService）

        private bool StartMoter()
        {
            // Use central motor service for start/update. Convert local UI units to service units if needed.
            try
            {
                // Ensure connection
                if (!_motorService.IsConnected)
                {
                    if (!_motorService.Connect())
                    {
                        _dialogService.ShowError("串口未连接，无法启动电机");
                        return false;
                    }
                }

                // Validate frequency
                double freqValue = CurrentFrequency;
                if (freqValue < freqMin || freqValue > freqMax)
                {
                    _dialogService.ShowWarning("频率错误！");
                    return false;
                }

                // Validate intensity: CurrentIntensity in this VM is fractional (e.g. 0.02 => 2%), while service expects percent
                double intensityPercent = CurrentIntensity * 100.0;
                if (intensityPercent < powerMin || intensityPercent > powerMax)
                {
                    _dialogService.ShowWarning("强度错误！");
                    return false;
                }

                // Set service parameters
                try
                {
                    _motorService.CurrentFrequency = freqValue;
                    _motorService.CurrentIntensity = intensityPercent;
                }
                catch (Exception ex)
                {
                    _logger?.Warn($"设置电机参数失败: {ex.Message}");
                }

                // If already running, update hardware; otherwise start
                bool ok;
                if (_motorService.IsRunning)
                {
                    ok = _motorService.UpdateHardware();
                }
                else
                {
                    ok = _motorService.Start();
                }

                if (!ok)
                {
                    _logger?.Warn("通过 MotorControlService 启动/更新电机失败，尝试回退的原始指令");
                    // Fallback: try raw commands (best-effort)
                    try
                    {
                        _motorService.SendRawCommand("s r0x98 8449");
                        _motorService.SendRawCommand($"s r0x99 {(ushort)(freqValue * 200)}");
                        _motorService.SendRawCommand($"s r0x9a {(ushort)(intensityPercent * 32.767)}");
                        _motorService.SendRawCommand("s r0x24 4");
                        return true;
                    }
                    catch (Exception ex)
                    {
                        _logger?.Warn($"回退发送原始指令失败: {ex.Message}");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error($"StartMoter Exception: {ex.Message}", ex);
                return false;
            }
        }

        private void StopMoter()
        {
            // Prefer using the shared motor service stop logic; keep raw command as fallback
            try
            {
                if (_motorService != null)
                {
                    try
                    {
                        _motorService.Stop();
                        EmergencyLogger.Log("ManulControl: _motorService.Stop() called");
                    }
                    catch (Exception ex)
                    {
                        EmergencyLogger.Log($"ManulControl: _motorService.Stop() threw: {ex.Message}");
                    }
                }

                // Fallback: try to send raw stop command in case service does not cover this path
                try
                {
                    _motorService?.SendRawCommand("s r0x24 0");
                    EmergencyLogger.Log("ManulControl: fallback SendRawCommand 's r0x24 0' attempted");
                }
                catch (Exception ex)
                {
                    EmergencyLogger.Log($"ManulControl: fallback SendRawCommand failed: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl: StopMoter top-level failed: {ex.Message}");
            }
        }

        #endregion

        #region 数据采集方法
        private void PrepareAcqust()
        {
            // Create a TCP listener
            tcpListener = new TcpListener(IPAddress.Any, 8234);
            try
            {
                tcpListener.Start();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"连接采集卡失败: {ex.Message}");
            }

            Thread.Sleep(30);

            // 异步接受客户端连接
            tcpListener.BeginAcceptTcpClient(new AsyncCallback(AcceptTcpClientCallback), null);
        }

        private void AcceptTcpClientCallback(IAsyncResult ar)
        {
            try
            {
                clientSocket = tcpListener.EndAcceptTcpClient(ar);
                networkStream = clientSocket.GetStream();

                // 配置采集卡
                if (ConfigAcquist())
                {
                    // 开始采集
                    StartAcquist();
                }
            }
            catch (Exception)
            {
                // 异常处理
            }
        }

        private bool ConfigAcquist()
        {
            // 采样配置命令
            byte[] paramSetBuf = {
                0x55, 0xEE,                 // 固定前缀
                0x80,                       // 写入指令
                0x0E,                       // 命令长度 14
                0x10, 0x01,                 // 固定保留字
                0x81,                       // ADC设置指令字
                0x00, 0x00, 0x00, 0x00,     // 采样范围
                0x01,                       // 参考选择
                0x01,                       // 采样深度
                0x00, 0x20, 0x00,           // 采样频率
                0x00,                       // 采样通道
            };

            // 结尾追加校验和
            paramSetBuf = AppendChecksum(paramSetBuf);

            // 配置成功返回数据
            byte[] paramSetSuccessBuf = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x81, 0x22, 0xFC };

            // 读取配置结果缓冲区
            byte[] paramSetRecvBuf = new byte[9];

            ClearNetworkBuffer();

            // Set ADC param.
            networkStream.Write(paramSetBuf, 0, paramSetBuf.Length);

            networkStream.Read(paramSetRecvBuf, 0, paramSetRecvBuf.Length);

            if (CompareTwoHexStr(paramSetSuccessBuf, paramSetRecvBuf))
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        private void StartAcquist()
        {
            // 开始采样命令
            byte[] samplingStartBuf = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x24, 0x10, 0x8D };

            // 发送指令
            networkStream.Write(samplingStartBuf, 0, samplingStartBuf.Length);

            // 开始异步读取数据
            try
            {
                networkStream.BeginRead(recvDataBuf, 0, recvDataBuf.Length, new AsyncCallback(ReceiveCallback), clientSocket);
                EmergencyLogger.Log("ManulControl: BeginRead started");
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl: BeginRead failed: {ex.Message}");
            }
        }

        private void StopAcquist()
        {
            // 停止采样指令
            byte[] samplingStopBuf = { 0x55, 0xEE, 0x80, 0x09, 0x10, 0x01, 0x24, 0x33, 0x00, 0x00, 0x00, 0x00, 0x34 };

            // 发送指令并关闭网络连接
            try
            {
                if (networkStream != null)
                {
                    networkStream.Write(samplingStopBuf, 0, samplingStopBuf.Length);
                    EmergencyLogger.Log("ManulControl: sampling stop command sent");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl: send sampling stop failed: {ex.Message}");
            }

            try { networkStream?.Close(); EmergencyLogger.Log("ManulControl: networkStream closed in StopAcquist"); } catch { }
            try { networkStream?.Dispose(); } catch { }
            try { clientSocket?.Close(); EmergencyLogger.Log("ManulControl: clientSocket closed in StopAcquist"); } catch { }
            try { clientSocket?.Dispose(); } catch { }
            try { tcpListener?.Stop(); EmergencyLogger.Log("ManulControl: tcpListener stopped in StopAcquist"); } catch { }
        }

        private void ReceiveCallback(IAsyncResult result)
        {
            try
            {
                int bytesRead = networkStream.EndRead(result);
                if (bytesRead > 0)
                {
                    ProcessReceivedData();

                    // 继续读取下一个数据包
                    networkStream.BeginRead(recvDataBuf, 0, recvDataBuf.Length, new AsyncCallback(ReceiveCallback), clientSocket);
                }
            }
            catch (Exception)
            {
                // 网络读取错误
            }
        }

        private void ProcessReceivedData()
        {
            if (recvDataBuf[0] == 0x55 && recvDataBuf[1] == 0xEE)
            {
                DateTime now = DateTime.Now;
                lastCaptureTime = now;
                Int16 dataLength = (Int16)(recvDataBuf[2] << 8 | recvDataBuf[3] - 4);
                int channels = 4;
                int bitwidth = 2;

                Int32 max1 = 0;

                for (int i = 0; i < dataLength / channels / bitwidth; i++)
                {
                    Int32 data1 = BitConverter.ToInt16(recvDataBuf, 7 + i * channels * bitwidth);

                    // 获取这批数据绝对值最大值
                    if (max1 < Math.Abs(data1))
                    {
                        max1 = Math.Abs(data1);
                    }
                }

                // 如果需要采集数据
                if (plotEnable)
                {
                    // 计算对应加速度值
                    double number = max1 * 4.0 / 0x8000 / 0.344 / 0.05;

                    // 节流UI更新，减少Dispatcher.Invoke频率
                    if ((DateTime.Now - _lastUIUpdate).TotalMilliseconds >= 100)
                    {
                        _lastUIUpdate = DateTime.Now;
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            CurrentAccelerationValue = number;
                            if (renderChat)
                            {
                                dataList.Add(new KeyValuePair<DateTime, double>(now, number));
                            }
                        });
                    }

                    // 若需要记录数据
                    if (recordData && !string.IsNullOrEmpty(logName))
                    {
                        string timeString = now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                        string text = $"{timeString},{captureIndex:0000000000},{CurrentFrequency},{CurrentIntensity * 100},{number:F10}";

                        lock (_logBufferLock)
                        {
                            logBuffer.Add(text);

                            if (captureIndex % 100 == 0)
                            {
                                try { File.AppendAllLines(logName, logBuffer); logBuffer.Clear(); }
                                catch (Exception) { /* 写入失败不中断采集 */ }
                            }
                        }
                    }

                    System.Threading.Interlocked.Increment(ref captureIndex);
                }
            }
        }

        private void ClearNetworkBuffer()
        {
            int availableBytes;
            byte[] releaseBuf = new byte[2048];

            // Process data within the buffer of the current socket.
            availableBytes = clientSocket.Available;
            while (availableBytes > 0)
            {
                if (releaseBuf.Length > availableBytes)
                {
                    networkStream.Read(releaseBuf, 0, availableBytes);
                }
                else
                {
                    networkStream.Read(releaseBuf, 0, releaseBuf.Length);
                }
                availableBytes = clientSocket.Available;
            }

            // Processing pulse signals
            networkStream.Read(releaseBuf, 0, releaseBuf.Length);
        }

        private byte[] AppendChecksum(byte[] data)
        {
            int checksum = 0;
            foreach (byte b in data)
            {
                checksum += b;
            }

            byte lowByte = (byte)(checksum & 0xFF);
            byte[] result = new byte[data.Length + 1];
            Array.Copy(data, result, data.Length);
            result[^1] = lowByte;

            return result;
        }

        private string ConvertByteArrayToHexStr(byte[] byteDatas)
        {
            StringBuilder builder = new StringBuilder();

            for (int i = 0; i < byteDatas.Length; i++)
            {
                builder.Append(string.Format("0x{0:X2},", byteDatas[i]));
            }

            return builder.ToString().Trim();
        }

        private bool CompareTwoHexStr(byte[] string1, byte[] string2)
        {
            if (string1.Length != string2.Length)
                return false;

            for (int i = 0; i < string1.Length; i++)
            {
                if (string1[i] != string2[i])
                    return false;
            }

            return true;
        }
        #endregion


        // 强度补偿方法
        private void IncreaseIntensity()
        {
            TargetIntensity += IntensityStep;
        }

        private void DecreaseIntensity()
        {
            TargetIntensity = Math.Max(0, TargetIntensity - IntensityStep); // 确保不小于0
        }

        private void ApplyIntensity()
        {
            CurrentIntensity = TargetIntensity;
            // Use motor service to apply intensity
            try
            {
                double intensityPercent = CurrentIntensity * 100.0;
                _motorService.CurrentIntensity = intensityPercent;
                if (_motorService.IsRunning)
                {
                    _motorService.UpdateHardware();
                }
                else
                {
                    // Start motor with new settings
                    StartMoter();
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl ApplyIntensity failed: {ex.Message}");
                StartMoter();
            }
        }

        // 频率补偿方法
        private void IncreaseFrequency()
        {
            TargetFrequency += FrequencyStep;
        }

        private void DecreaseFrequency()
        {
            TargetFrequency = Math.Max(0, TargetFrequency - FrequencyStep); // 确保不小于0
        }

        private void ApplyFrequency()
        {
            CurrentFrequency = TargetFrequency;
            try
            {
                _motorService.CurrentFrequency = CurrentFrequency;
                if (_motorService.IsRunning)
                {
                    _motorService.UpdateHardware();
                }
                else
                {
                    StartMoter();
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl ApplyFrequency failed: {ex.Message}");
                StartMoter();
            }
        }

        // 强度置零方法
        private void ZeroIntensity()
        {
            TargetIntensity = 0;
            CurrentIntensity = TargetIntensity;
            try
            {
                // Set service intensity to zero and update/stop
                _motorService.CurrentIntensity = 0;
                if (_motorService.IsRunning)
                {
                    _motorService.UpdateHardware();
                    _motorService.Stop();
                }
                else
                {
                    // Ensure motor is stopped
                    _motorService.Stop();
                }
                EmergencyLogger.Log("ManulControl: ZeroIntensity applied via motor service");
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulControl ZeroIntensity failed: {ex.Message}");
                // fallback to previous behavior
                StartMoter();
                StopMoter();
            }
        }

        #region INotifyPropertyChanged 实现
        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        #endregion

        #region INavigationAware 实现
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            EmergencyLogger.Log($"ManulControl[{_instanceId}]: OnNavigatedTo called. isSubscribed={_isEmergencySubscribed}");
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            try
            {
                _logger?.Info("ManulControl页面离开，停止电机...");
                StopSystem();
                updateTimeTimer?.Stop();
                updateValueTimer?.Stop();

                // (do not unsubscribe here; keep subscription alive while ViewModel exists)
                EmergencyLogger.Log($"ManulControl[{_instanceId}]: OnNavigatedFrom called");
                _logger?.Info("ManulControl页面已卸载");
            }
            catch (Exception ex)
            {
                _logger?.Error("ManulControl OnNavigatedFrom 停止电机异常", ex);
            }
        }

        private void HandleEmergencyStop()
        {
            try
            {
                _logger?.Info($"ManulControl[{_instanceId}] 收到紧急停机事件，开始执行强制停止流程");
                EmergencyLogger.Log($"ManulControl[{_instanceId}]: HandleEmergencyStop invoked");

                // Ensure UI thread
                Application.Current.Dispatcher.Invoke(() =>
                {
                    try
                    {
                        updateTimeTimer?.Stop();
                        updateValueTimer?.Stop();
                        plotEnable = false;
                        isAcquisitionRunning = false;
                        try { StopAcquist(); } catch (Exception ex) { EmergencyLogger.Log($"ManulControl: StopAcquist failed in handler: {ex.Message}"); }
                        try { networkStream?.Close(); } catch { }
                        try { clientSocket?.Close(); } catch { }
                        try { tcpListener?.Stop(); } catch { }
                        try { StopSystem(); } catch (Exception ex) { EmergencyLogger.Log($"ManulControl: StopSystem failed in handler: {ex.Message}"); }
                        try { _motorService?.StopAndDisconnect(); } catch (Exception ex) { EmergencyLogger.Log($"ManulControl: motor StopAndDisconnect failed in handler: {ex.Message}"); }
                        EmergencyLogger.Log($"ManulControl[{_instanceId}]: HandleEmergencyStop completed");
                    }
                    catch (Exception ex) { EmergencyLogger.Log($"ManulControl: HandleEmergencyStop top-level failed: {ex.Message}"); }
                });
            }
            catch (Exception ex) { EmergencyLogger.Log($"ManulControl: HandleEmergencyStop invoke failed: {ex.Message}"); }
        }

        // Expose emergency handler for direct invocation
        public void OnEmergencyStop()
        {
            EmergencyLogger.Log($"ManulControl[{_instanceId}]: OnEmergencyStop invoked directly");
            HandleEmergencyStop();
        }
        
        // Keep ViewModel alive in region to avoid multiple instances/subscription issues
        public bool KeepAlive => true;
         #endregion

        #region IDisposable 实现
        private bool disposed = false;

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    updateTimeTimer?.Stop();
                    updateValueTimer?.Stop();
                    StopMoter();

                    // 电机断连通过服务管理
                    try { _motorService.StopAndDisconnect(); EmergencyLogger.Log("ManulControl: Dispose called StopAndDisconnect"); } catch (Exception ex) { EmergencyLogger.Log($"ManulControl: Dispose StopAndDisconnect failed: {ex.Message}"); }

                    try { StopAcquist(); } catch (Exception ex) { _logger?.Warn($"停止采集异常: {ex.Message}"); }

                    networkStream?.Dispose();
                    clientSocket?.Dispose();
                    tcpListener?.Stop();

                    // 刷新剩余日志
                    lock (_logBufferLock)
                    {
                        if (logBuffer.Count > 0 && !string.IsNullOrEmpty(logName))
                        {
                            try { File.AppendAllLines(logName, logBuffer); logBuffer.Clear(); } catch (Exception ex) { _logger?.Warn($"刷新日志文件异常: {ex.Message}"); }
                        }
                    }
                }

                disposed = true;
            }
        }

        ~ManulControlViewModel()
        {
            Dispose(false);
        }
        #endregion
    }

}
