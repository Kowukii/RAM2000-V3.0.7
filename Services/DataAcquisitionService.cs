using Microsoft.Data.Sqlite;
using Prism.Mvvm;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using RAM100_PRISM_2.Events;
using Prism.Events;
using System.Text.Json;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 加速度数据模型，包含4通道加速度测量值
    /// </summary>
    public class AccelerationData : EventArgs
    {
        /// <summary>
        /// 时间戳
        /// </summary>
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// 采集索引
        /// </summary>
        public long CaptureIndex { get; set; }

        /// <summary>
        /// 频率值（Hz）
        /// </summary>
        public double Frequency { get; set; }

        /// <summary>
        /// 强度值
        /// </summary>
        public double Intensity { get; set; }

        /// <summary>
        /// 4个通道的数值
        /// </summary>
        public double Ch1Value { get; set; }
        public double Ch2Value { get; set; }
        public double Ch3Value { get; set; }
        public double Ch4Value { get; set; }

        /// <summary>
        /// 获取4个通道中的最大值
        /// </summary>
        public double MaxValue => Math.Max(Math.Max(Ch1Value, Ch2Value), Ch3Value);

        /// <summary>
        /// 实测频率（Hz），来自FFT分析
        /// </summary>
        public double MeasuredFrequency { get; set; }

        /// <summary>
        /// 振幅（mm），来自加速度信号计算
        /// </summary>
        public double AmplitudeMm { get; set; }
    }

    public interface IDataAcquisitionService : INotifyPropertyChanged
    {
        event EventHandler<AccelerationData> DataReceived;
        bool IsConnected { get; }
        string ConnectionStatus { get; }
        bool IsRecording { get; }
        double CurrentFrequency { get; set; }
        double CurrentIntensity { get; set; }
        void StartSystem();
        void StopSystem();
        void StartRecording();
        void StopRecording();
        int SaveInterval { get; set; }
        int DisplayInterval { get; set; }
        void SetExperimentMode(string mode, string presetName = "", string recipeContent = "");
    }

    public class DataAcquisitionService : BindableBase, IDataAcquisitionService, IDisposable
    {
        private readonly IDatabaseService _dbService;
        private readonly ITimeSeriesStore _timeSeriesStore;
        private readonly IMotorControlService _motorService; // 引入电机控制
        private readonly SignalAnalysisService _signalAnalysis;
        private long? _currentSequenceId;
        private string _currentMode = "";
        private string _currentRecipeContent = "";
        private string _currentPresetName = "";
        private double _maxCh1, _maxCh2, _maxCh3, _maxCh4;

        private readonly ILogService _logger;
        public event EventHandler<AccelerationData> DataReceived;
        private readonly IEventAggregator _eventAggregator;

        private int _saveInterval = 100; // 默认改为 1，即每一条都存
        public int SaveInterval
        {
            get => _saveInterval;
            set
            {
                if (SetProperty(ref _saveInterval, value))
                {
                    _logger.Info($"存储间隔已更改为: {value}");
                }
            }
        }

        private int _displayInterval = 500;
        public int DisplayInterval
        {
            get => _displayInterval;
            set => SetProperty(ref _displayInterval, value);
        }

        private TcpListener _tcpListener;
        private TcpClient _clientSocket;
        private NetworkStream _networkStream;
        private readonly List<byte> _tcpBuffer = new List<byte>(10240);
        private const int FRAME_SIZE = 1032;

        // 命令与响应定义 
        private readonly byte[] _configCmdTemplate = { // short
            0x55, 0xEE, 0x80, 0x0E, 0x10, 0x01, 0x81,
            0x00, 0x00, 0x00, 0x00, // 各通道电压输入范围
            0x00,                   // 参考电源
            0x01,                   // 采样数据有效位
            0x00, 0x20, 0x00,       // 采样率
            0x00                    // 采样通道
        };
        private readonly byte[] _configCmdTemplateLong = { // long
            0x55, 0xEE, 0x80, 0x24, 0x10, 0x01, 0x81,
            0x00, 0x00, 0x00, 0x00, // 各通道电压输入范围
            0x00,                   // 参考电源
            0x01,                   // 采样数据有效位
            0x00, 0x20, 0x00,       // 采样率 8192
            0x00,                    // 采样通道

            0x00, 0x00, 0x03, 0xE8,  // 设置N点采样数目，0x03E8,1000点
            0x00, 0x00, 0x00, 0x01,  // 设置定时采样间隔， 0x01，1秒
            0x00,                    // 第26字节固定为0x33，才能设置定时采样间隔
            0x00, 0x00, 0x00, 0x00, 0x00,       //保留字节
            0x01, 0x01, 0x01, 0x02,   // 模式设置，0-ADC模式，1-IEPE模式，2-电流模式
            0x00, 0x00, 0x00, 0x00,   // 保留字节

        };
        private readonly byte[] _samplingStartCmd = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x24, 0x10, 0x8D };
        private readonly byte[] _samplingStopCmd = { 0x55, 0xEE, 0x80, 0x09, 0x10, 0x01, 0x24, 0x33, 0x00, 0x00, 0x00, 0x00, 0x34 };
        private readonly byte[] _configSuccessResponse = { 0x55, 0xEE, 0x00, 0x05, 0x10, 0x01, 0x81, 0x22, 0xFC };

        private CancellationTokenSource _cts;
        private Task _runTask;
        private Task _persistenceTask;
        private long _captureIndex = 0;
        private long _lastTimestampTicks = 0; // 用于时序检查
        private volatile bool _isRecordingField = false; // 后端线程安全标志
        private readonly Channel<AccelerationData> _dataChannel = Channel.CreateBounded<AccelerationData>(
            new BoundedChannelOptions(10000)
            {
                FullMode = BoundedChannelFullMode.Wait  // 满时短暂等待，保证数据完整
            });

        private SqliteConnection _dbConn;

        private StreamWriter debugLogWriter;
        private readonly object debugLogLock = new object();

        private string _connectionStatus = "未连接";
        public string ConnectionStatus { get => _connectionStatus; private set => SetProperty(ref _connectionStatus, value); }

        private bool _isRecording = false;
        public bool IsRecording
        {
            get => _isRecording;
            private set
            {
                _isRecordingField = value;
                SetProperty(ref _isRecording, value);
            }
        }

        public bool IsConnected => _clientSocket != null && _clientSocket.Connected;
        public double CurrentFrequency { get; set; } = 60;
        public double CurrentIntensity { get; set; } = 1;

        private double _f1, _f2, _f3, _f4;
        private const double BASE_FACTOR = 4.0 / 32768.0 / 0.344;

        // 新增：可配置的第4通道处理器（将原始short转换为要写入/显示的double值）
        private Func<short, double> _ch4Processor;

        // 序列开始时间，用于计算真实时间戳
        private DateTime _sequenceStartTime;
        // 采样率 8192 Hz（设备配置 0x002000）
        public const double SAMPLE_RATE_HZ = 8192.0;

        public DataAcquisitionService(
            IEventAggregator eventAggregator,
            ILogService logger,
            IDatabaseService dbService,
            ITimeSeriesStore timeSeriesStore,
            IMotorControlService motorService)
        {
            _dbService = dbService;
            _timeSeriesStore = timeSeriesStore;
            _motorService = motorService;

            _eventAggregator = eventAggregator;
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Subscribe(OnRecordingStateChanged);
            _logger = logger; // 构造函数注入

            // 初始化信号分析服务（8192Hz采样率，2048点FFT，100ms分析间隔）
            _signalAnalysis = new SignalAnalysisService(SAMPLE_RATE_HZ, 2048, 100);

            _logger.Info("数据采集服务已启动");

            LoadSensorConfig();

            // 设置默认的 Ch4 处理器
            // 不在构造函数里硬编码处理器以避免与 ProcessCh4Value 中的默认逻辑冲突
            _ch4Processor = null;

            _persistenceTask = Task.Run(() => PersistenceConsumerAsync());
        }

        /// <summary>
        /// 允许外部按需配置第4通道的处理逻辑（例如：电压->温度的转换、滤波、校准等）
        /// </summary>
        /// <param name="processor">一个将 raw short 转换为 double 的函数</param>
        public void SetCh4Processor(Func<short, double> processor)
        {
            if (processor == null) throw new ArgumentNullException(nameof(processor));
            _ch4Processor = processor;
            _logger?.Info("已更新 Ch4 值处理方法");
        }

        /// <summary>
        /// 内部调用：将原始 short 值转换为用于保存/显示的 double 值
        /// </summary>
        private double ProcessCh4Value(short raw)
        {
            // 优先使用可配置的处理器
            if (_ch4Processor != null)
            {
                try { return _ch4Processor(raw); }
                catch (Exception ex) { _logger?.Error("Ch4 处理器执行异常", ex); }
            }

            // 将原始 ADC 值转换为电压（使用 _f4，来自 SensorConfig）
            double voltage = Math.Abs(raw) * _f4;

            // 将电压 1-5V 映射到温度 0-600°C： T = (V - 1) / (5 - 1) * 600
            const double vMin = 1.0;
            const double vMax = 5.0;
            const double tempMax = 600.0;

            double temp = (voltage - vMin) / (vMax - vMin) * tempMax;

            // 限幅和异常处理
            if (double.IsNaN(temp) || double.IsInfinity(temp))
            {
                _logger?.Warn($"Ch4 转换异常: raw={raw}, _f4={_f4}, voltage={voltage}");
                return 0.0;
            }

            // 记录异常情况便于排查
            if (voltage > vMax || temp >= tempMax || temp <= 0)
            {
                //_logger?.Debug($"Ch4 debug: raw={raw}, _f4={_f4:F6}, voltage={voltage:F6}V, temp={temp:F2}C");
            }

            if (temp < 0) temp = 0;
            if (temp > tempMax) temp = tempMax;

            return temp;
        }

        #region 控制方法
        public void StartSystem()
        {
            if (_runTask != null && !_runTask.IsCompleted) return;
            _cts = new CancellationTokenSource();
            _runTask = Task.Run(() => ListenAsync(_cts.Token));
            _signalAnalysis.StartAnalysis();
        }

        public void StopSystem()
        {
            _cts?.Cancel();
            CleanupSession();
            _signalAnalysis.StopAnalysis();
        }

        public void SetExperimentMode(string mode, string presetName = "", string recipeContent = "")
        {
            _currentMode = mode ?? "";
            _currentPresetName = presetName ?? "";
            _currentRecipeContent = recipeContent ?? "";
        }

        public void StartRecording()
        {
            //string fileName = $"Log_{DateTime.Now:yyyyMMdd_HHmmss}.csv";
            //_currentLogFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", fileName);
            //File.WriteAllText(_currentLogFilePath, "Timestamp,Index,Ch1,Ch2,Ch3,Ch4\n");
            //_captureIndex = 0;
            //IsRecording = true;
            //WriteDebugLog($"[录制启动] {fileName}");

            // 1. 开启新序列，记录电机当前的实时参数
            _currentSequenceId = _dbService.StartNewSequence(
                _currentPresetName,
                _motorService.CurrentFrequency,
                _motorService.CurrentIntensity,
                this.SaveInterval,
                _currentMode,
                _currentRecipeContent);
            RuntimeLogger.Info("开始记录: " + _currentMode);

            // 记录序列开始时间，用于计算真实时间戳
            _sequenceStartTime = DateTime.Now;
            Interlocked.Exchange(ref _captureIndex, 0);
            IsRecording = true;
            _dbService.LogEvent("INFO", "数据录制序列开始", _currentSequenceId);
        }

        public void StopRecording()
        {
            if (_currentSequenceId.HasValue)
            {
                _dbService.FinalizeSequence(_currentSequenceId.Value, _maxCh1, _maxCh2, _maxCh3, _maxCh4);
                _dbService.StopSequence(_currentSequenceId.Value);
                RuntimeLogger.Ok("记录完成: " + _currentMode);
                _maxCh1 = _maxCh2 = _maxCh3 = _maxCh4 = 0;
                _currentSequenceId = null;
            }
            IsRecording = false;
            _dbService.LogEvent("INFO", "数据录制序列停止");
            //IsRecording = false;
            //WriteDebugLog("[录制停止]");
        }
        #endregion

        #region 连接与握手核心
        // 超时配置常量
        private const int ConnectTimeoutMs = 10000;      // 连接超时 10 秒
        private const int ConfigTimeoutMs = 5000;        // 配置响应超时 5 秒
        private const int ReadTimeoutMs = 5000;           // 数据读取超时 5 秒

        private async Task ListenAsync(CancellationToken token)
        {
            try
            {
                // --- 第一步：建立连接（带超时） ---
                _tcpListener = new TcpListener(IPAddress.Any, 8234);
                _tcpListener.Start();
                ConnectionStatus = "等待连接...";
                WriteDebugLog("TCP 监听已启动 (8234)");

                using (token.Register(() => _tcpListener.Stop()))
                using (var connectCts = new CancellationTokenSource(ConnectTimeoutMs))
                using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, connectCts.Token))
                {
                    WriteDebugLog("await _tcpListener.AcceptTcpClientAsync() with timeout");
                    var connectTask = _tcpListener.AcceptTcpClientAsync();
                    if (await Task.WhenAny(connectTask, Task.Delay(Timeout.Infinite, linkedCts.Token)) == connectTask)
                    {
                        _clientSocket = connectTask.Result;
                    }
                    else
                    {
                        WriteDebugLog("连接超时");
                        return;
                    }
                    _networkStream = _clientSocket.GetStream();
                }
                WriteDebugLog("已连接");
                ConnectionStatus = "已连接";

                // --- 第二步：发送【配置指令】并校验返回（带超时） ---
                byte[] finalConfigCmd = AppendChecksum(_configCmdTemplateLong);
                WriteDebugLog("发送配置指令: " + BitConverter.ToString(finalConfigCmd));

                using var configCts = CancellationTokenSource.CreateLinkedTokenSource(token, new CancellationTokenSource(ConfigTimeoutMs).Token);
                await _networkStream.WriteAsync(finalConfigCmd, 0, finalConfigCmd.Length, configCts.Token);

                byte[] configResp = new byte[9];
                int readCount = await _networkStream.ReadAsync(configResp, 0, configResp.Length, configCts.Token);

                string respStr = BitConverter.ToString(configResp);
                string respDisplay = readCount > 0 ? respStr.Substring(0, Math.Min(readCount * 3, respStr.Length)) : "(空)";
                WriteDebugLog($"收到配置响应: 长度={readCount}, 内容={respDisplay}");
                WriteDebugLog($"期望响应: {BitConverter.ToString(_configSuccessResponse)}");

                bool configSuccess = false;
                
                // 方式1: 检查二进制响应
                
                if (readCount > 0 && configResp[0] == 0x54 && configResp[1] == 0x43 && configResp[2] == 0x50) // "TCP"
                {
                    string asciiResponse = System.Text.Encoding.ASCII.GetString(configResp, 0, readCount);
                    WriteDebugLog($"硬件返回ASCII响应: {asciiResponse}");
                    WriteDebugLog("硬件配置确认成功 (ASCII响应)");
                    configSuccess = true;
                }
                // 方式2: 检查ASCII文本响应 (如 "TCP-Connect")
                else if (readCount == 9 && configResp.SequenceEqual(_configSuccessResponse))
                {
                    WriteDebugLog("硬件配置确认成功 (二进制响应)");
                    configSuccess = true;
                }

                if (!configSuccess)
                {
                    WriteDebugLog("硬件配置未确认或返回错误");
                    return;
                }

                // --- 第三步：发送【开始采样指令】 ---
                WriteDebugLog("发送开始采样指令: " + BitConverter.ToString(_samplingStartCmd));
                await _networkStream.WriteAsync(_samplingStartCmd, 0, _samplingStartCmd.Length, token);

                // --- 第四步：进入数据循环读取 ---
                ConnectionStatus = "数据采集中";
                byte[] readBuf = new byte[4096];
                while (!token.IsCancellationRequested)
                {
                    // 数据读取加独立超时：硬件断线后最多等待 ReadTimeoutMs 即退出循环
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    readCts.CancelAfter(ReadTimeoutMs);
                    try
                    {
                        int bytesRead = await _networkStream.ReadAsync(readBuf, 0, readBuf.Length, readCts.Token);
                        if (bytesRead == 0) break;

                        lock (_tcpBuffer)
                        {
                            _tcpBuffer.AddRange(readBuf.Take(bytesRead));
                            ParseBuffer(token);
                        }
                    }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested)
                    {
                        // 外层 token 未取消，是 readCts 超时 → 硬件断线，退出采集循环
                        WriteDebugLog($"数据读取超时（{ReadTimeoutMs}ms），硬件可能已断线");
                        break;
                    }
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                WriteDebugLog("运行异常: " + ex.Message);
            }
            finally
            {
                // --- 第五步：退出时发送【停止采样指令】 ---
                await StopHardwareSampling();
            }
        }

        private async Task StopHardwareSampling()
        {
            try
            {
                if (_networkStream != null && _networkStream.CanWrite)
                {
                    WriteDebugLog("发送停止采样指令: " + BitConverter.ToString(_samplingStopCmd));
                    await _networkStream.WriteAsync(_samplingStopCmd, 0, _samplingStopCmd.Length);
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn($"停止硬件采样指令发送失败: {ex.Message}");
            }
            finally
            {
                _networkStream?.Dispose();
                _clientSocket?.Dispose();
                _tcpListener?.Stop();
                ConnectionStatus = "已停止";
            }
        }

        private void ParseBuffer(CancellationToken token)
        {
            const int FRAME_SIZE = 1032;
            lock (_tcpBuffer)
            {
                while (_tcpBuffer.Count >= FRAME_SIZE)
                {
                    // 1. 寻找包头
                    if (_tcpBuffer[0] == 0x55 && _tcpBuffer[1] == 0xEE)
                    {
                        // 2. 验证长度位
                        int reportedLen = (_tcpBuffer[2] << 8) | _tcpBuffer[3];

                        // 如果长度位不符合 1032 附近，说明这是数据区里的"伪包头"
                        if (reportedLen < 1000 || reportedLen > 1040)
                        {
                            _tcpBuffer.RemoveAt(0);
                            continue;
                        }

                        // 3. 确认为有效包
                        byte[] frame = new byte[FRAME_SIZE];
                        _tcpBuffer.CopyTo(0, frame, 0, FRAME_SIZE);
                        ProcessPacket(frame, token);
                        _tcpBuffer.RemoveRange(0, FRAME_SIZE);
                    }
                    else
                    {
                        _tcpBuffer.RemoveAt(0);
                    }
                }
            }
        }

        private void ProcessPacket(byte[] frame, CancellationToken token)
        {
            try
            {
                Int16 dataLength = (Int16)(frame[2] << 8 | (frame[3] - 4));
                int sampleCount = dataLength / 8; // 4通道 * 2字节 = 8字节每组

                // 用于显示的峰值数据（m4 不再取最大值）
                int m1 = 0, m2 = 0, m3 = 0;
                double m4 = 0.0;

                // 收集本包所有Ch1原始值用于信号分析
                var ch1RawSamples = new List<double>();

                for (int i = 0; i < sampleCount; i++)
                {
                    int offset = 7 + i * 8;
                    if (offset + 7 >= frame.Length) break;

                    short r1 = BitConverter.ToInt16(frame, offset + 0);
                    short r2 = BitConverter.ToInt16(frame, offset + 2);
                    short r3 = BitConverter.ToInt16(frame, offset + 4);
                    short r4 = BitConverter.ToInt16(frame, offset + 6);

                    // 记录峰值用于显示
                    if (Math.Abs(r1) > m1) m1 = Math.Abs(r1);
                    if (Math.Abs(r2) > m2) m2 = Math.Abs(r2);
                    if (Math.Abs(r3) > m3) m3 = Math.Abs(r3);

                    // 收集Ch1加速度值用于信号分析
                    ch1RawSamples.Add(Math.Abs(r1) * _f1);

                    // 对第四通道直接使用处理后的值（不取最大值）
                    double ch4Value = ProcessCh4Value(r4);
                    m4 = ch4Value;

                    // 计算数据库存储用的时间戳（采样率 8192Hz）
                    long currentIndex = Interlocked.Read(ref _captureIndex);
                    double secondsFromStart = currentIndex / SAMPLE_RATE_HZ;
                    var dbTimestamp = _sequenceStartTime.AddSeconds(secondsFromStart);

                    // 实时显示用当前时间（使用Interlocked保证可见性）
                    Interlocked.Exchange(ref _lastTimestampTicks, DateTime.Now.Ticks);

                    // 判断是否需要保存/显示（使用volatile字段读取IsRecording状态）
                    bool shouldSave = _isRecordingField && (currentIndex % SaveInterval == 0);

                    var data = new AccelerationData
                    {
                        Timestamp = dbTimestamp,
                        CaptureIndex = currentIndex,
                        Frequency = _motorService.CurrentFrequency,
                        Intensity = _motorService.CurrentIntensity,
                        Ch1Value = Math.Abs(r1) * _f1,
                        Ch2Value = Math.Abs(r2) * _f2,
                        Ch3Value = Math.Abs(r3) * _f3,
                        Ch4Value = ch4Value // 使用处理后的数值写入数据库
                    };

                    Interlocked.Increment(ref _captureIndex);

                    // 保存点到数据库，非阻塞异步写入，不阻塞采样循环
                    if (shouldSave)
                    {
                        _ = _dataChannel.Writer.WriteAsync(data, token);
                    }
                }

                // 将Ch1数据送入信号分析服务（异步计算，不阻塞采样）
                if (ch1RawSamples.Count > 0)
                {
                    _signalAnalysis.FeedData(ch1RawSamples.ToArray());
                }

                // 显示：使用峰值数据，按 DisplayInterval 节流
                long displayIndex = Interlocked.Read(ref _captureIndex);
                if (DisplayInterval > 0 && displayIndex % DisplayInterval < sampleCount)
                {
                    // 读取信号分析结果（volatile字段，线程安全）
                    double measuredFreq = _signalAnalysis.DominantFrequency;
                    double amplitudeMm = _signalAnalysis.AmplitudeMm;

                    var displayData = new AccelerationData
                    {
                        Timestamp = new DateTime(Interlocked.Read(ref _lastTimestampTicks)),
                        CaptureIndex = displayIndex,
                        Frequency = _motorService.CurrentFrequency,
                        Intensity = _motorService.CurrentIntensity,
                        Ch1Value = m1 * _f1,
                        Ch2Value = m2 * _f2,
                        Ch3Value = m3 * _f3,
                        Ch4Value = m4, // 显示处理后的值
                        MeasuredFrequency = measuredFreq,
                        AmplitudeMm = amplitudeMm
                    };
                    if (displayData.Ch1Value > _maxCh1) _maxCh1 = displayData.Ch1Value;
                    if (displayData.Ch2Value > _maxCh2) _maxCh2 = displayData.Ch2Value;
                    if (displayData.Ch3Value > _maxCh3) _maxCh3 = displayData.Ch3Value;
                    if (displayData.Ch4Value > _maxCh4) _maxCh4 = displayData.Ch4Value;
                    if (displayData.Ch1Value > _maxCh1) _maxCh1 = displayData.Ch1Value;
                    if (displayData.Ch2Value > _maxCh2) _maxCh2 = displayData.Ch2Value;
                    if (displayData.Ch3Value > _maxCh3) _maxCh3 = displayData.Ch3Value;
                    if (displayData.Ch4Value > _maxCh4) _maxCh4 = displayData.Ch4Value;
                    DataReceived?.Invoke(this, displayData);
                }
            }
            catch (Exception ex)
            {
                _logger.Error("ProcessPacket处理异常", ex);
            }
        }

        private byte[] AppendChecksum(byte[] data)
        {
            int checksum = 0;
            foreach (byte b in data) checksum += b;
            byte[] result = new byte[data.Length + 1];
            Array.Copy(data, result, data.Length);
            result[data.Length] = (byte)(checksum & 0xFF);
            return result;
        }
        #endregion

        #region 持久化与辅助逻辑
        private async Task PersistenceConsumerAsync()
        {
            var batch = new List<AccelerationData>();
            while (await _dataChannel.Reader.WaitToReadAsync())
            {
                while (_dataChannel.Reader.TryRead(out var data))
                {
                    batch.Add(data);
                    if (batch.Count >= 50) { await ExecuteBatchSave(batch); batch.Clear(); }
                }
                if (batch.Count > 0) { await ExecuteBatchSave(batch); batch.Clear(); }
            }
        }

        private async Task ExecuteBatchSave(List<AccelerationData> dataList)
        {
            try
            {
                // 调用统一的数据库服务进行批量存储
                if (_currentSequenceId.HasValue)
                {
                    await Task.Run(() => {
                            _timeSeriesStore.SaveBatch(_currentSequenceId.Value, dataList);
                        });
                }
            }
            catch (Exception ex)
            {
                _logger.Error("ExecuteBatchSave处理异常", ex);
            }
        }

        private void LoadSensorConfig()
        {
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "SensorConfig.json");
            SensorConfig config = new SensorConfig();
            try
            {
                if (File.Exists(configPath)) config = JsonSerializer.Deserialize<SensorConfig>(File.ReadAllText(configPath));
                else { Directory.CreateDirectory(Path.GetDirectoryName(configPath)); File.WriteAllText(configPath, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true })); }
            }
            catch (Exception ex) { _logger?.Warn($"加载传感器配置失败，使用默认值: {ex.Message}"); }
            _f1 = BASE_FACTOR / (config.Ch1SensorFactor == 0 ? 0.0204 : config.Ch1SensorFactor);
            _f2 = BASE_FACTOR / (config.Ch2SensorFactor == 0 ? 0.0204 : config.Ch2SensorFactor);
            _f3 = BASE_FACTOR / (config.Ch3SensorFactor == 0 ? 0.0204 : config.Ch3SensorFactor);
            _f4 = BASE_FACTOR / (config.Ch4SensorFactor == 0 ? 0.0204 : config.Ch4SensorFactor);
        }

       
        private void WriteDebugLog(string message)
        {
            //string msg = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
            //System.Diagnostics.Debug.WriteLine(msg);
            //lock (debugLogLock) { debugLogWriter?.WriteLine(msg); }
            //_logger.Debug(message);
        }

        private void CleanupSession()
        {
            try { _networkStream?.Dispose(); _clientSocket?.Dispose(); _tcpListener?.Stop(); }
            catch (Exception ex) { _logger?.Warn($"清理会话资源时出错: {ex.Message}"); }
        }

        public void Dispose()
        {
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Unsubscribe(OnRecordingStateChanged);
            _cts?.Cancel();
            CleanupSession();
            _signalAnalysis?.Dispose();
            _dataChannel.Writer.TryComplete();
            _dbConn?.Dispose();
            debugLogWriter?.Dispose();
        }

        private void OnRecordingStateChanged(bool isRecording) { if (isRecording) StartRecording(); else StopRecording(); }
        #endregion
    }

    
}
