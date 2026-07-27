using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.ComponentModel;

namespace RAM100_PRISM_2.ViewModels
{
    public class accDataViewModel : BindableBase, INavigationAware, IRegionMemberLifetime
    {
        private readonly IDataAcquisitionService _dataService;
        private readonly ILogService _logger;
        public bool KeepAlive => true;

        private readonly InternalSimulator _simulator;

        // 绘图专用缓冲区（滑动窗口）
        private readonly object _bufferLock = new object();
        //public List<KeyValuePair<DateTime, double>> ChartBuffer { get; } = new List<KeyValuePair<DateTime, double>>();
        public List<AccelerationData> ChartBuffer { get; } = new List<AccelerationData>();
        private const int MAX_CHART_POINTS = 1000; // 图表显示最近1000个点

        // --- 绑定属性 ---
        // --- 4通道实时数值显示 ---
        //private double _currentValue;
        //public double CurrentValue
        //{
        //    get => _currentValue;
        //    set => SetProperty(ref _currentValue, value);
        //}
        private double _ch1Value;
        public double Ch1Value { get => _ch1Value; set => SetProperty(ref _ch1Value, value); }

        private double _ch2Value;
        public double Ch2Value { get => _ch2Value; set => SetProperty(ref _ch2Value, value); }

        private double _ch3Value;
        public double Ch3Value { get => _ch3Value; set => SetProperty(ref _ch3Value, value); }

        private double _ch4Value;
        public double Ch4Value { get => _ch4Value; set => SetProperty(ref _ch4Value, value); }

        // 新增：温度绑定（通常来自 Ch4 的处理结果）
        private double _temperature;
        public double Temperature { get => _temperature; set => SetProperty(ref _temperature, value); }

        // 新增：频率绑定（与加速度显示同步）
        private double _frequency;
        public double Frequency { get => _frequency; set => SetProperty(ref _frequency, value); }

        // 新增：实测频率（FFT分析结果）
        private double _measuredFrequency;
        public double MeasuredFrequency { get => _measuredFrequency; set => SetProperty(ref _measuredFrequency, value); }

        // 新增：振幅（mm，信号分析结果）
        private double _amplitudeMm;
        public double AmplitudeMm { get => _amplitudeMm; set => SetProperty(ref _amplitudeMm, value); }

        // --- -----通道可见性控制----- ---
        // --- 辅助属性：计算当前有几个通道是开着的 ---
        private int ActiveChannelCount =>
            (IsCh1Visible ? 1 : 0) +
            (IsCh2Visible ? 1 : 0) +
            (IsCh3Visible ? 1 : 0) +
            (IsCh4Visible ? 1 : 0);

        // --- 修改后的属性定义 ---

        private bool _isCh1Visible = true;
        public bool IsCh1Visible
        {
            get => _isCh1Visible;
            set
            {
                // 核心逻辑：如果要关闭(value==false) 且 当前只有1个开着，则不允许修改，直接返回
                if (!value && ActiveChannelCount <= 1) return;

                SetProperty(ref _isCh1Visible, value);
            }
        }

        private bool _isCh2Visible = true;
        public bool IsCh2Visible
        {
            get => _isCh2Visible;
            set
            {
                if (!value && ActiveChannelCount <= 1) return;
                SetProperty(ref _isCh2Visible, value);
            }
        }

        private bool _isCh3Visible = true;
        public bool IsCh3Visible
        {
            get => _isCh3Visible;
            set
            {
                if (!value && ActiveChannelCount <= 1) return;
                SetProperty(ref _isCh3Visible, value);
            }
        }

        private bool _isCh4Visible = true;
        public bool IsCh4Visible
        {
            get => _isCh4Visible;
            set
            {
                if (!value && ActiveChannelCount <= 1) return;
                SetProperty(ref _isCh4Visible, value);
            }
        }

        // --- -------连接状态--------- ---
        private string _connectionStatus;
        public string ConnectionStatus
        {
            get => _connectionStatus;
            set => SetProperty(ref _connectionStatus, value);
        }
        // --- ------------------------ ---
        public bool IsRecording => _dataService.IsRecording;

        // --- 命令 ---
        public DelegateCommand StartRecordCommand { get; }
        public DelegateCommand StopRecordCommand { get; }
        public DelegateCommand OpenSettingsCommand { get; }

        // --- 设置弹窗 ---
        private bool _isSettingsOpen;
        public bool IsSettingsOpen
        {
            get => _isSettingsOpen;
            set => SetProperty(ref _isSettingsOpen, value);
        }

        // 显示节流：多少个点显示一次
        private int _displayThrottle = 500;
        public int DisplayThrottle
        {
            get => _displayThrottle;
            set
            {
                if (SetProperty(ref _displayThrottle, value))
                {
                    _dataService.DisplayInterval = value;
                }
            }
        }

        // 存储节流：多少个点存储一次（1=全量存储）
        private int _saveThrottle = 100;
        public int SaveThrottle
        {
            get => _saveThrottle;
            set
            {
                if (SetProperty(ref _saveThrottle, value))
                {
                    _dataService.SaveInterval = value;
                }
            }
        }

        // 刷新间隔：毫秒
        private int _refreshInterval = 1000;
        public int RefreshInterval
        {
            get => _refreshInterval;
            set
            {
                if (SetProperty(ref _refreshInterval, value) && _displayUpdateTimer != null)
                {
                    _displayUpdateTimer.Interval = value;
                }
            }
        }

        private System.Timers.Timer _displayUpdateTimer;

        public accDataViewModel(IDataAcquisitionService dataService, ILogService logger)
        {
            _dataService = dataService;
            _logger = logger;

            StartRecordCommand = new DelegateCommand(() => _dataService.StartRecording());
            StopRecordCommand = new DelegateCommand(() => _dataService.StopRecording());
            OpenSettingsCommand = new DelegateCommand(() => IsSettingsOpen = !IsSettingsOpen);

            // 初始化节流设置（从 Service 读取当前值）
            _displayThrottle = _dataService.DisplayInterval;
            _saveThrottle = _dataService.SaveInterval;
            RaisePropertyChanged(nameof(DisplayThrottle));
            RaisePropertyChanged(nameof(SaveThrottle));

            // 初始化模拟器
            _simulator = new InternalSimulator(_dataService, _logger);

            // 绑定开关命令
            ToggleSimulatorCommand = new DelegateCommand<bool?>(OnToggleSimulator);

            // 初始化刷新定时器（用于DisplayResultValue）
            _displayUpdateTimer = new System.Timers.Timer(_refreshInterval);
            _displayUpdateTimer.Elapsed += (s, e) =>
            {
                // 同步用于界面缓冲显示的值，保证温度与加速度的显示刷新频率一致
                DisplayResultValue = ResultValue;
                DisplayTemperature = Temperature;
                DisplayMeasuredFrequency = MeasuredFrequency;
                DisplayAmplitudeMm = AmplitudeMm;
            };
            _displayUpdateTimer.Start();

            // 初始化连接状态显示
            ConnectionStatus = _dataService.ConnectionStatus;

            // 订阅 Service 的属性变更，这样 ConnectionStatus 能及时更新到界面
            if (_dataService is INotifyPropertyChanged npc)
            {
                npc.PropertyChanged += DataService_PropertyChanged;
            }
        }

        private void DataService_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ConnectionStatus")
            {
                // 保证在 UI 线程更新属性
                try
                {
                    Application.Current?.Dispatcher?.BeginInvoke(new Action(() =>
                    {
                        ConnectionStatus = _dataService.ConnectionStatus;
                    }));
                }
                catch
                {
                    // 无法访问 Dispatcher 时直接设置
                    ConnectionStatus = _dataService.ConnectionStatus;
                }
            }
        }

        // --- 模拟器 ---
        private bool _isSimulationMode;
        public bool IsSimulationMode
        {
            get => _isSimulationMode;
            set => SetProperty(ref _isSimulationMode, value);
        }

        public DelegateCommand<bool?> ToggleSimulatorCommand { get; }

        private async void OnToggleSimulator(bool? isChecked)
        {
            if (isChecked == true)
            {
                // 1. 确保主系统已启动并在监听 8234
                _dataService.StartSystem();

                // 2. 延迟一下确保 Listener 已启动，然后启动模拟器
                await Task.Delay(500);
                bool success = await _simulator.StartAsync();
                if (success)
                {
                    _logger.Info("模拟器已启动");
                }
                else
                {
                    _logger.Warn("模拟器启动失败，可能硬件已连接");
                    IsSimulationMode = false;
                    RaisePropertyChanged(nameof(IsSimulationMode));
                }
            }
            else
            {
                _simulator.Stop();
                _logger.Info("模拟器已停止");
                // 根据需要决定是否停止主服务
                // _dataService.StopSystem();
            }
        }
        // --- 显示模式 ---
        private bool _isDeveloperMode = false; // 默认为用户模式
        public bool IsDeveloperMode
        {
            get => _isDeveloperMode;
            set => SetProperty(ref _isDeveloperMode, value);
        }

        private double _resultValue;
        public double ResultValue
        {
            get => _resultValue;
            set => SetProperty(ref _resultValue, value);
        }

        // 半秒更新一次的显示值（用于UI面板绑定）
        private double _displayResultValue;
        public double DisplayResultValue
        {
            get => _displayResultValue;
            set => SetProperty(ref _displayResultValue, value);
        }

        // 新增：用于界面上缓冲显示的温度值（与 DisplayResultValue 同步刷新频率）
        private double _displayTemperature;
        public double DisplayTemperature
        {
            get => _displayTemperature;
            set => SetProperty(ref _displayTemperature, value);
        }

        // 缓冲显示的实测频率
        private double _displayMeasuredFrequency;
        public double DisplayMeasuredFrequency
        {
            get => _displayMeasuredFrequency;
            set => SetProperty(ref _displayMeasuredFrequency, value);
        }

        // 缓冲显示的振幅
        private double _displayAmplitudeMm;
        public double DisplayAmplitudeMm
        {
            get => _displayAmplitudeMm;
            set => SetProperty(ref _displayAmplitudeMm, value);
        }

        // --- 数据包 ---
        private AccelerationData _latestDataPacket;

        // --- 数据回调 ---
        private double _latestValueFromService;

        private void OnDataReceived(object sender, Services.AccelerationData data)
        {
            // 1. 暂存整个对象，以便 RefreshUI 时提取 Ch1-Ch4 的值
            _latestDataPacket = data;

            // 2. 写入缓冲区
            // 重要：锁对象必须与 View 层一致。View 层使用 lock(_viewModel.ChartBuffer)，所以这里也锁 ChartBuffer
            lock (ChartBuffer)
            {
                ChartBuffer.Add(data);

                // 保持滑动窗口大小
                if (ChartBuffer.Count > MAX_CHART_POINTS)
                {
                    ChartBuffer.RemoveAt(0);
                }
            }

            // 将 display 包通知给订阅者（通常是视图）
            try
            {
                DisplayPacketReceived?.Invoke(this, data);
            }
            catch (Exception ex) { _logger?.Warn($"DisplayPacketReceived 事件处理异常: {ex.Message}"); }
        }

        // 新增：当服务发来用于显示的包时触发此事件（用于视图以相同速率刷新图表）
        public event EventHandler<RAM100_PRISM_2.Services.AccelerationData> DisplayPacketReceived;

        // --- 供 View 定时调用的刷新方法 ---
        public void RefreshUI()
        {
            if (_latestDataPacket != null)
            {
                // 更新界面上的数字显示
                Ch1Value = _latestDataPacket.Ch1Value;
                Ch2Value = _latestDataPacket.Ch2Value;
                Ch3Value = _latestDataPacket.Ch3Value;
                Ch4Value = _latestDataPacket.Ch4Value;

                // 同步温度显示（假设 Ch4 表示温度，主数据流快速更新此属性）
                Temperature = _latestDataPacket.Ch4Value;

                // 同步频率显示（与加速度一起更新）
                Frequency = _latestDataPacket.Frequency;

                // 同步信号分析结果
                MeasuredFrequency = _latestDataPacket.MeasuredFrequency;
                AmplitudeMm = _latestDataPacket.AmplitudeMm;

                // 投票算法计算合成加速度（用户模式使用）
                // CH4 为温度通道，不参与加速度投票计算
                double[] currentValues = { Ch1Value, Ch2Value, Ch3Value };
                ResultValue = CalculateVotedValue(currentValues);

                // 防御性检查：ResultValue 不应等于温度（若相等，记录警告以便排查）
                try
                {
                    if (_logger != null && Math.Abs(ResultValue - Temperature) < 1e-6)
                    {
                        _logger.Warn($"检测到 ResultValue 与 Temperature 相等，可能数据源或处理逻辑异常。Result={ResultValue}, Temp={Temperature}");
                    }
                }
                catch (Exception ex) { _logger?.Warn($"数据校验日志异常: {ex.Message}"); }
            }

            // 更新状态
            ConnectionStatus = _dataService.ConnectionStatus;

            // 更新按钮状态
            RaisePropertyChanged(nameof(IsRecording));
            StartRecordCommand.RaiseCanExecuteChanged();
            StopRecordCommand.RaiseCanExecuteChanged();
        }

        /// <summary>
        /// 区间投票算法实现
        /// </summary>
        private double CalculateVotedValue(double[] values)
        {
            // 1. 过滤长期小于 0.5 的低值（不参与投票）
            var activeValues = values.Where(v => v >= 1).ToList();

            // 2. 如果没有任何传感器活跃，按 0 显示
            if (activeValues.Count == 0) return 0.0;

            // 3. 如果只有一个传感器活跃，直接返回其值
            if (activeValues.Count == 1) return activeValues[0];

            // 4. 构建选区边界 (每一个活跃值产生一个 [v-2.5, v+2.5] 的区间)
            // 我们记录所有区间的起始点(Type=Start)和结束点(Type=End)
            var boundaries = new List<(double Pos, int Type)>();
            foreach (var v in activeValues)
            {
                boundaries.Add((v - 2.5, 1));  // 1 代表区间开始
                boundaries.Add((v + 2.5, -1)); // -1 代表区间结束
            }

            // 按坐标从小到大排序
            var sortedBoundaries = boundaries.OrderBy(b => b.Pos).ToList();

            int maxOverlap = 0;
            int currentOverlap = 0;
            double bestRegionStart = 0;
            double bestRegionEnd = 0;

            // 5. 扫描线算法：寻找重叠最多的区间
            for (int i = 0; i < sortedBoundaries.Count; i++)
            {
                currentOverlap += sortedBoundaries[i].Type;

                if (currentOverlap > maxOverlap)
                {
                    maxOverlap = currentOverlap;
                    // 记录当前最密集区域的开始
                    bestRegionStart = sortedBoundaries[i].Pos;
                    // 预测结束位置（下一个边界点）
                    if (i + 1 < sortedBoundaries.Count)
                        bestRegionEnd = sortedBoundaries[i + 1].Pos;
                }
                else if (currentOverlap == maxOverlap && maxOverlap > 0)
                {
                    // 如果并列，则合并或更新当前重叠区域的长度
                    if (i + 1 < sortedBoundaries.Count)
                        bestRegionEnd = sortedBoundaries[i + 1].Pos;
                }
            }

            // 6. 取重叠最多区域的中值
            // 如果存在多个并列的最大重叠区，此逻辑会取最后一个（可根据需求优化为取覆盖最广的）
            double result = (bestRegionStart + bestRegionEnd) / 2.0;

            // 防御性处理：结果不应小于0
            return Math.Max(0, result);
        }

        // --- 导航处理 ---
        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            // 防止重复订阅
            _dataService.DataReceived -= OnDataReceived;
            _dataService.DataReceived += OnDataReceived;
            // 启动系统（如果尚未启动）
            _dataService.StartSystem();
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            _dataService.DataReceived -= OnDataReceived; // 必须取消订阅

            if (_dataService is INotifyPropertyChanged npc)
            {
                npc.PropertyChanged -= DataService_PropertyChanged;
            }
        }

        //private void OnDataReceived(object sender, Services.AccelerationData e)
        //{
        //    throw new NotImplementedException();
        //}

        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
    }
}