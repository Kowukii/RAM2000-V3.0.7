using NationalInstruments.DAQmx; 
using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using System;
using System.Collections.Generic;
using System.Linq;
using DaqTask = NationalInstruments.DAQmx.Task;
using System.Windows.Threading;



namespace RAM100_PRISM_2.ViewModels
{
    public class NiDirectViewModel : BindableBase, INavigationAware, IRegionMemberLifetime
    {
        public bool KeepAlive => true;

        // --- NI-DAQmx 核心成员 ---
        private DaqTask _niTask;
        private AnalogSingleChannelReader _niReader;
        private System.Threading.CancellationTokenSource _cts;
        private string _physicalChannel = "cDAQ1Mod1/ai1"; // !!! 这里的名称必须和 NI MAX 中一致
        private DispatcherTimer _timer;

        // --- UI 绘图缓冲区 ---
        public double[] DisplayBuffer { get; } = new double[1000]; // 固定显示1000个点
        private readonly object _bufferLock = new object();
        public List<KeyValuePair<DateTime, double>> ChartBuffer { get; } = new List<KeyValuePair<DateTime, double>>();
        private const int MAX_CHART_POINTS = 1000;

        private double _latestValue;
        private double _currentValue;
        public double CurrentValue
        {
            get => _currentValue;
            set => SetProperty(ref _currentValue, value);
        }

        private string _connectionStatus = "等待启动...";
        public string ConnectionStatus
        {
            get => _connectionStatus;
            set => SetProperty(ref _connectionStatus, value);
        }

       

        // --- 命令 ---
        public DelegateCommand StartHardwareCommand { get; }
        public DelegateCommand StopHardwareCommand { get; }

        public NiDirectViewModel()
        {
            StartHardwareCommand = new DelegateCommand(StartNIHardware);
            StopHardwareCommand = new DelegateCommand(StopNIHardware);

            // 在 ViewModel 内部启动定时器，每 100ms 刷新一次 UI 属性
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _timer.Tick += (s, e) => RefreshUI();
            _timer.Start();
        }

        public void RefreshUI()
        {
            RaisePropertyChanged(nameof(CurrentValue));
            RaisePropertyChanged(nameof(ConnectionStatus));
        }

        // --- 核心：启动 NI 硬件采集 ---
        private void StartNIHardware()
        {
            try
            {
                StopNIHardware();
                _niTask = new DaqTask("MyNiTask");

                // 1. 量程匹配：-5.0 到 5.0，灵敏度：50.0
                _niTask.AIChannels.CreateAccelerometerChannel(
                    _physicalChannel,
                    "",
                    AITerminalConfiguration.Pseudodifferential,
                    -5.0, 5.0,              // 匹配截图中的最大值5/最小值-5
                    50.0,                   // 匹配截图中的灵敏度 50
                    AIAccelerometerSensitivityUnits.MillivoltsPerG,
                    AIExcitationSource.Internal,
                    0.004,
                    AIAccelerationUnits.G);

                // 2. 采样率匹配：6400 Hz
                // 注意：NI-9230 的采样率是离散的，6400 是它的标准速率之一
                _niTask.Timing.ConfigureSampleClock(
                    "",
                    6400,                   // 匹配截图中的 6.4k
                    SampleClockActiveEdge.Rising,
                    SampleQuantityMode.ContinuousSamples,
                    1000);

                _niTask.Stream.ConfigureInputBuffer(50000);

                _niTask.Control(TaskAction.Verify);
                _niTask.Start();

                _niReader = new AnalogSingleChannelReader(_niTask.Stream);
                _cts = new System.Threading.CancellationTokenSource();

                // 建议增加读取块的大小，提高在高采样率下的稳定性
                BeginRead(_cts.Token);

                ConnectionStatus = "硬件已连接: 6.4kHz / 50mV/g";
            }
            catch (Exception ex)
            {
                ConnectionStatus = "错误: " + ex.Message;
                StopNIHardware();
            }
        }

        private async void BeginRead(System.Threading.CancellationToken token)
        {
            // 2. 循环条件中增加 !token.IsCancellationRequested
            while (!token.IsCancellationRequested && _niTask != null)
            {
                try
                {
                    // 异步读取数据块
                    double[] data = await System.Threading.Tasks.Task.Run(() =>
                    {
                        // 在读取前再次检查是否已取消
                        if (token.IsCancellationRequested) return null;
                        return _niReader.ReadMultiSample(1000);
                    }, token);

                    if (data != null && data.Length > 0)
                    {
                        _latestValue = data.Last();

                        lock (_bufferLock)
                        {
                            // 极速滚动算法：将旧数据左移，填入新数据
                            int len = data.Length;
                            if (len >= DisplayBuffer.Length)
                            {
                                Array.Copy(data, len - DisplayBuffer.Length, DisplayBuffer, 0, DisplayBuffer.Length);
                            }
                            else
                            {
                                Array.Copy(DisplayBuffer, len, DisplayBuffer, 0, DisplayBuffer.Length - len);
                                Array.Copy(data, 0, DisplayBuffer, DisplayBuffer.Length - len, len);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    // 如果是因为停止导致的错误，直接退出循环
                    break;
                }
            }
        }

        private void StopNIHardware()
        {
            _cts?.Cancel();
            _timer?.Stop();
            _niTask?.Stop();
            _niTask?.Dispose();
            _niTask = null;
            _cts?.Dispose();
            _cts = null;
            ConnectionStatus = "已停止";
        }

       

        // --- 导航处理 ---
        public void OnNavigatedTo(NavigationContext navigationContext) { }
        public void OnNavigatedFrom(NavigationContext navigationContext) => StopNIHardware();
        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    }
}
