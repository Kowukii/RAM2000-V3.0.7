using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Models;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.Utils;
using RAM100_PRISM_2.Events;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Threading;

namespace RAM100_PRISM_2.ViewModels
{
    public class AutoRightWidgetViewModel : BindableBase, IDisposable, INavigationAware
    {
        private readonly ILogService _logger;
        private readonly IMotorControlService _motorService;
        private readonly IDataAcquisitionService _dataService;
        private readonly IPresetService _presetService;
        private readonly IDialogService _dialogService;
        private readonly IEventAggregator _eventAggregator; // add field
        private readonly IFrequencyPollingService _pollingService;

        // 配方类型
        private PresetType _currentPresetType = PresetType.FrequencyIntensity;

        // 私有字段（电机控制相关）
        private bool isSystemRunning = false;

        // 预设文件相关字段
        private PresetFileInfo _selectedPresetFile;
        private string _selectedPresetFileName = "未选择";
        private bool _isAutoRunning = false;

        // 自动执行状态字段
        private string _currentStage = "等待开始";
        private string _timeRemaining = "00:00:00";
        private double _progressPercentage = 0;
        private string _totalRunTime = "00:00:00";
        private string _completedStages = "0/0";
        private string _statusBackground = "#F8F9F9";
        private int _currentStageIndex = 0;

        // 强度相关属性
        
        private double _targetIntensity = 0;
        private double _intensityStep = 1;

        // 频率相关属性
        
        private double _targetFrequency = 60.0;
        private double _frequencyStep = 0.1;

        // 加速度相关属性（新增）
        private double _targetAcc = 1.0;
        private double _actualAcc = 0.0;
        private double[] _latestAccValues = new double[4];
        private DispatcherTimer _accControlLoopTimer;

        // 频率轮询相关
        private FrequencyConfig _frequencyConfig;
        private List<double> _originalFrequencies = new List<double>();
        private double _pollingIntensity = 2.0;

        private string _currentTime = DateTime.Now.ToString("HH:mm:ss");

        // 定时器
        private DispatcherTimer updateTimeTimer;
        private Timer executionTimer;
        private int totalDurationSeconds;
        private int elapsedSeconds;
        private int currentStageDurationSeconds;
        private int currentStageElapsedSeconds;

        #region 属性

        // 预设文件相关属性
        public ObservableCollection<PresetFileInfo> PresetFiles { get; } = new ObservableCollection<PresetFileInfo>();

        public PresetFileInfo SelectedPresetFile
        {
            get => _selectedPresetFile;
            set
            {
                if (SetProperty(ref _selectedPresetFile, value))
                {
                    SelectedPresetFileName = value?.Name ?? "未选择";
                    _ = LoadPresetDetailsAsync();
                    RaisePropertyChanged(nameof(HasPresetSelected));
                    RaisePropertyChanged(nameof(CanStartAuto));
                }
            }
        }

        public string SelectedPresetFileName
        {
            get => _selectedPresetFileName;
            set => SetProperty(ref _selectedPresetFileName, value);
        }

        public bool HasPresetSelected => SelectedPresetFile != null;

        public ObservableCollection<PresetStageInfo> SelectedPresetDetails { get; } = new ObservableCollection<PresetStageInfo>();

        // 自动运行状态
        public bool IsAutoRunning
        {
            get => _isAutoRunning;
            set
            {
                if (SetProperty(ref _isAutoRunning, value))
                {
                    RaisePropertyChanged(nameof(CanStartAuto));
                    RaisePropertyChanged(nameof(CanStopAuto));
                    StatusBackground = value ? "#E8F5E8" : "#F8F9F9";
                }
            }
        }

        public bool CanStartAuto => !IsAutoRunning && HasPresetSelected;
        public bool CanStopAuto => IsAutoRunning;

        // 执行状态属性
        public string CurrentStage
        {
            get => _currentStage;
            set => SetProperty(ref _currentStage, value);
        }

        public string TimeRemaining
        {
            get => _timeRemaining;
            set => SetProperty(ref _timeRemaining, value);
        }

        public double ProgressPercentage
        {
            get => _progressPercentage;
            set => SetProperty(ref _progressPercentage, value);
        }

        public string TotalRunTime
        {
            get => _totalRunTime;
            set => SetProperty(ref _totalRunTime, value);
        }

        public string CompletedStages
        {
            get => _completedStages;
            set => SetProperty(ref _completedStages, value);
        }

        public string StatusBackground
        {
            get => _statusBackground;
            set => SetProperty(ref _statusBackground, value);
        }

        public int CurrentStageIndex
        {
            get => _currentStageIndex;
            set => SetProperty(ref _currentStageIndex, value);
        }

        // 强度属性
        public double CurrentIntensity
        {
            get => _motorService.CurrentIntensity;
            set
            {
                _motorService.CurrentIntensity = value;
                RaisePropertyChanged();
            }
        }

        public double TargetIntensity
        {
            get => _targetIntensity;
            set
            {
                _targetIntensity = Math.Round(value, 2);
                RaisePropertyChanged();
            }
        }

        public double IntensityStep
        {
            get => _intensityStep;
            set
            {
                _intensityStep = value;
                RaisePropertyChanged();
            }
        }

        // 频率属性
        public double CurrentFrequency
        {
            get => _motorService.CurrentFrequency;
            set
            {
                _motorService.CurrentFrequency = value;
                RaisePropertyChanged();
            }
        }

        public double TargetFrequency
        {
            get => _targetFrequency;
            set
            {
                _targetFrequency = Math.Round(value, 1);
                RaisePropertyChanged();
            }
        }

        public double FrequencyStep
        {
            get => _frequencyStep;
            set
            {
                _frequencyStep = value;
                RaisePropertyChanged();
            }
        }

        public string CurrentTime
        {
            get => _currentTime;
            set
            {
                _currentTime = value;
                RaisePropertyChanged();
            }
        }

        // 加速度属性（新增）
        public double TargetAcc
        {
            get => _targetAcc;
            set => SetProperty(ref _targetAcc, value);
        }

        public double ActualAcc
        {
            get => _actualAcc;
            set => SetProperty(ref _actualAcc, value);
        }

        public PresetType CurrentPresetType
        {
            get => _currentPresetType;
            set => SetProperty(ref _currentPresetType, value);
        }

        // 系统运行状态
        public bool IsSystemRunning
        {
            get => isSystemRunning;
            set
            {
                isSystemRunning = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(CanStartSystem));
                RaisePropertyChanged(nameof(CanStopSystem));
                RaisePropertyChanged(nameof(CanStartAuto));
            }
        }

        public bool CanStartSystem => !IsSystemRunning;
        public bool CanStopSystem => IsSystemRunning;

        #endregion

        #region 命令

        // 启动和停止命令
        public DelegateCommand StartCommand { get; }
        public DelegateCommand StopCommand { get; }

        // 预设文件命令
        public DelegateCommand RefreshPresetsCommand { get; }
        public DelegateCommand StartAutoCommand { get; }
        public DelegateCommand StopAutoCommand { get; }

        #endregion

        public AutoRightWidgetViewModel(ILogService logger, IMotorControlService motorService, IDataAcquisitionService dataService, IPresetService presetService, IDialogService dialogService, IEventAggregator eventAggregator, IFrequencyPollingService pollingService)
        {
            _logger = logger;
            _motorService = motorService;
            _dataService = dataService;
            _presetService = presetService;
            _dialogService = dialogService;
            _eventAggregator = eventAggregator; // store
            _pollingService = pollingService;
            _pollingService.LoadConfig();
            _frequencyConfig = _pollingService.CurrentConfig;
            _originalFrequencies = new List<double>(_frequencyConfig.Frequencies);
            _logger.Info($"AutoRightWidgetViewModel 已创建, 频率列表: [{string.Join(", ", _originalFrequencies)}]Hz");

            // 订阅紧急停机事件
            EmergencyLogger.Log("AutoRight: subscribing to MotorEmergencyStopEvent");
            _eventAggregator?.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Subscribe(() =>
             {
                 Application.Current.Dispatcher.Invoke(() =>
                 {
                     try
                     {
                         WriteDebugLog("收到紧急停机事件: 停止所有计时器并断开电机");
                         EmergencyLogger.Log("AutoRightWidgetViewModel: received MotorEmergencyStopEvent");

                         // 停止定时器和控制循环
                         _accControlLoopTimer?.Stop(); EmergencyLogger.Log("AutoRight: accControlLoopTimer stopped");
                         updateTimeTimer?.Stop(); EmergencyLogger.Log("AutoRight: updateTimeTimer stopped");
                         executionTimer?.Stop(); EmergencyLogger.Log("AutoRight: executionTimer stopped");

                         // 停止自动执行标志
                         IsAutoRunning = false; EmergencyLogger.Log("AutoRight: IsAutoRunning=false set");

                         // 立即停止并断开电机
                         try { _motorService.Stop(); EmergencyLogger.Log("AutoRight: motor Stop called"); } catch { EmergencyLogger.Log("AutoRight: motor Stop failed"); }
                         try { _motorService.Disconnect(); EmergencyLogger.Log("AutoRight: motor Disconnect called"); } catch { EmergencyLogger.Log("AutoRight: motor Disconnect failed"); }

                     }
                     catch (Exception ex) { _logger?.Warn($"处理紧急停机事件失败: {ex.Message}"); EmergencyLogger.Log($"AutoRight: handler failed: {ex.Message}"); }
                 });
             });

            // 初始化加速度控制循环定时器
            _accControlLoopTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _accControlLoopTimer.Tick += AccControlLoop;

            // 订阅数据接收事件
            _dataService.DataReceived += OnDataReceived;

            // 初始化命令
            StartCommand = new DelegateCommand(StartSystem, () => !IsSystemRunning).ObservesProperty(() => IsSystemRunning);
            StopCommand = new DelegateCommand(StopSystem, () => IsSystemRunning).ObservesProperty(() => IsSystemRunning);

            RefreshPresetsCommand = new DelegateCommand(async () => await RefreshPresetsAsync());
            StartAutoCommand = new DelegateCommand(StartAutoProcess, () => CanStartAuto).ObservesProperty(() => CanStartAuto);
            StopAutoCommand = new DelegateCommand(StopAutoProcess, () => CanStopAuto).ObservesProperty(() => CanStopAuto);

        }

        public void OnNavigatedTo(NavigationContext navigationContext)
        {

            InitializeTimers();

            if (_motorService.Connect() || _motorService.IsConnected)
            {

            }
            else
            {
                _dialogService.ShowError("电机初始化失败，请检查连接！");
            }

            // 订阅电机服务属性变化（先取消，防止重复订阅）
            _motorService.PropertyChanged -= OnMotorServicePropertyChanged;
            _motorService.PropertyChanged += OnMotorServicePropertyChanged;

            // 加载预设文件
            _ = RefreshPresetsAsync();
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            _motorService.PropertyChanged -= OnMotorServicePropertyChanged;
            _dataService.DataReceived -= OnDataReceived;
            _accControlLoopTimer?.Stop();
            updateTimeTimer?.Stop();
            StopAutoProcess();
            _motorService.StopAndDisconnect();
        }

        public bool IsNavigationTarget(NavigationContext navigationContext)
        {
            return false;
        }

        private void InitializeTimers()
        {
            // 更新时间定时器
            updateTimeTimer = new DispatcherTimer();
            updateTimeTimer.Interval = TimeSpan.FromSeconds(1);
            updateTimeTimer.Tick += (s, e) =>
            {
                CurrentTime = DateTime.Now.ToString("HH:mm:ss");
            };
            updateTimeTimer.Start();
        }

        private void OnMotorServicePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IMotorControlService.CurrentIntensity))
            {
                Application.Current.Dispatcher.Invoke(() => 
                {
                    // 触发属性变更通知，让UI重新获取属性值
                    RaisePropertyChanged(nameof(CurrentIntensity));
                });
            }
            else if (e.PropertyName == nameof(IMotorControlService.CurrentFrequency))
            {
                Application.Current.Dispatcher.Invoke(() => 
                {
                    // 触发属性变更通知，让UI重新获取属性值
                    RaisePropertyChanged(nameof(CurrentFrequency));
                });
            }
        }

        private void OnDataReceived(object s, AccelerationData e)
        {
            _latestAccValues[0] = e.Ch1Value;
            _latestAccValues[1] = e.Ch2Value;
            _latestAccValues[2] = e.Ch3Value;
            _latestAccValues[3] = e.Ch4Value;
            ActualAcc = _latestAccValues[0]; // 仅使用第一个传感器的数据
        }

        // 加速度控制循环（参考AutoControlViewModel）
        private void AccControlLoop(object sender, EventArgs e)
        {
            if (!IsAutoRunning || CurrentPresetType != PresetType.Acceleration || !_motorService.IsRunning)
            {
                _accControlLoopTimer.Stop();
                return;
            }

            double diff = TargetAcc - ActualAcc;
            double step = AutoControlLogic.GetIntensityIncrement(diff);

            if (Math.Abs(step) > 0.0001)
            {
                _motorService.CurrentIntensity = Math.Clamp(_motorService.CurrentIntensity + step, 0, 55);
                _motorService.UpdateHardware();
                // 注意：不需要设置CurrentIntensity和CurrentFrequency属性，
                // 因为属性的get方法会直接返回_motorService.CurrentIntensity和_motorService.CurrentFrequency
                // 电机服务的PropertyChanged事件会触发OnMotorServicePropertyChanged，
                // 从而触发RaisePropertyChanged通知UI更新
            }
        }

        #region 预设文件管理

        private async Task RefreshPresetsAsync()
        {
            try
            {
                PresetFiles.Clear();
                WriteDebugLog("开始刷新预设列表");

                var files = await _presetService.GetPresetFilesAsync();

                foreach (var presetInfo in files)
                {
                    PresetFiles.Add(presetInfo);
                    WriteDebugLog($"加载预设成功: {presetInfo.Name} ({presetInfo.PresetType})");
                }

                if (PresetFiles.Any())
                {
                    SelectedPresetFile = PresetFiles.First();
                    WriteDebugLog($"默认选中第一个预设: {SelectedPresetFile.Name}");
                }
                else
                {
                    WriteDebugLog("未找到任何预设文件");
                    _dialogService.ShowWarning("未找到任何预设文件，请检查presets文件夹");
                }
            }
            catch (Exception ex)
            {
                WriteDebugLog($"刷新预设列表失败: {ex.Message}");
                _dialogService.ShowError($"加载预设文件失败: {ex.Message}");
            }
        }

        private async Task LoadPresetDetailsAsync()
        {
            SelectedPresetDetails.Clear();
            WriteDebugLog("开始加载预设详情");

            if (SelectedPresetFile == null)
            {
                WriteDebugLog("没有选中的预设文件");
                return;
            }

            try
            {
                WriteDebugLog($"加载预设文件: {SelectedPresetFile.FilePath}");
                var preset = await _presetService.LoadPresetAsync(SelectedPresetFile.FilePath);

                if (preset == null)
                {
                    WriteDebugLog("预设文件解析为null");
                    return;
                }

                CurrentPresetType = preset.PresetType ?? PresetType.FrequencyIntensity;
                WriteDebugLog($"配方类型: {CurrentPresetType}");

                int index = 1;

                if (CurrentPresetType == PresetType.FrequencyIntensity && preset.TimeSlots != null)
                {
                    WriteDebugLog($"找到 {preset.TimeSlots.Count} 个时间段（频率强度型）");
                    foreach (var timeSlot in preset.TimeSlots)
                    {
                        var stageInfo = new PresetStageInfo
                        {
                            Index = index++,
                            Duration = timeSlot.Duration,
                            Frequency = timeSlot.Frequency,
                            Intensity = timeSlot.Intensity,
                            Acceleration = 0,
                            Description = $"阶段{index-1}: {timeSlot.Duration}分钟, 频率: {timeSlot.Frequency}Hz, 功率: {timeSlot.Intensity}%"
                        };
                        SelectedPresetDetails.Add(stageInfo);
                        WriteDebugLog($"添加阶段: {stageInfo.Description}");
                    }
                }
                else if (CurrentPresetType == PresetType.Acceleration && preset.AccelerationTimeSlots != null)
                {
                    WriteDebugLog($"找到 {preset.AccelerationTimeSlots.Count} 个时间段（加速度型）");
                    foreach (var timeSlot in preset.AccelerationTimeSlots)
                    {
                        var stageInfo = new PresetStageInfo
                        {
                            Index = index++,
                            Duration = timeSlot.Duration,
                            Acceleration = timeSlot.Acceleration,
                            Frequency = 0,
                            Intensity = 0,
                            Description = $"阶段{index-1}: {timeSlot.Duration}分钟, 加速度: {timeSlot.Acceleration}g"
                        };
                        SelectedPresetDetails.Add(stageInfo);
                        WriteDebugLog($"添加阶段: {stageInfo.Description}");
                    }
                }
                else
                {
                    WriteDebugLog("预设中没有时间段数据");
                }

                WriteDebugLog($"成功加载 {SelectedPresetDetails.Count} 个阶段详情");
            }
            catch (Exception ex)
            {
                WriteDebugLog($"加载预设详情失败: {ex.Message}");
                _dialogService.ShowError($"加载预设详情失败: {ex.Message}");
            }
        }

        

        private async void StartAutoProcess()
        {
            if (SelectedPresetFile == null || SelectedPresetDetails.Count == 0)
            {
                _dialogService.ShowWarning("请先选择有效的预设文件");
                return;
            }

            

            try
            {
                // 停止已有的计时器
                if (executionTimer != null)
                {
                    executionTimer.Stop();
                    executionTimer.Dispose();
                    executionTimer = null;
                }

                // 恢复原始频率列表，避免使用被污染的数据
                _frequencyConfig.Frequencies = new List<double>(_originalFrequencies);

                // 计算总时长（秒）
                totalDurationSeconds = (int)Math.Ceiling(SelectedPresetDetails.Sum(d => d.Duration) * 60);
                elapsedSeconds = 0;
                // ????????????????????
                var recipeContent = CurrentPresetType == PresetType.Acceleration
                    ? string.Join("; ", SelectedPresetDetails.Select(
                        (s, idx) => $"段{idx+1}:{s.Acceleration}g/{s.Duration}min"))
                    : string.Join("; ", SelectedPresetDetails.Select(
                        (s, idx) => $"段{idx+1}:{s.Frequency}Hz/{s.Intensity}%/{s.Duration}min"));
                _dataService.SetExperimentMode("配方模式", SelectedPresetFile.Name, recipeContent);
                _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(true);

                
                // 初始化阶段索引和计时器
                CurrentStageIndex = 0;
                currentStageElapsedSeconds = 0;
                currentStageDurationSeconds = 0;

                // 加速度型配方：启动前先进行频率轮询，找到最佳频率
                if (CurrentPresetType == PresetType.Acceleration && _frequencyConfig?.Frequencies?.Count > 1)
                {
                    _logger.Info("配方模式：开始频率轮询");
                    CurrentStage = "频率轮询中...";
                    var orderedFreqs = await _pollingService.PollAsync(_pollingIntensity, () => _latestAccValues);
                    _frequencyConfig.Frequencies = orderedFreqs;
                    _logger.Info($"配方模式：频率轮询完成, 顺序: [{string.Join(", ", orderedFreqs)}]Hz");
                }

                // 启动第一个阶段
                if (SelectedPresetDetails.Count > 0)
                {
                    StartCurrentStage();
                }

                // 创建并启动计时器
                executionTimer = new System.Timers.Timer(1000);
                executionTimer.AutoReset = true; // 确保自动重置
                executionTimer.Elapsed += OnTimerElapsed;
                
                // 先设置UI状态
                ProgressPercentage = 0;
                CompletedStages = $"0/{SelectedPresetDetails.Count}";
                TotalRunTime = "00:00:00";
                TimeRemaining = TimeSpan.FromSeconds(totalDurationSeconds).ToString(@"hh\:mm\:ss");
                
                // 延迟100ms后启动计时器，避免立即触发阶段切换
                System.Threading.Thread.Sleep(100);
                executionTimer.Start();
                
                // 最后设置运行状态
                IsAutoRunning = true;

                WriteDebugLog($"开始执行配方: {SelectedPresetFile.Name}, 总时长: {totalDurationSeconds}秒, 共 {SelectedPresetDetails.Count} 个阶段");
                WriteDebugLog($"当前阶段索引: {CurrentStageIndex}, 阶段总数: {SelectedPresetDetails.Count}");
            }
            catch (Exception ex)
            {
                WriteDebugLog($"启动过程失败: {ex.Message}");
                _dialogService.ShowError($"启动失败: {ex.Message}");
            }
        }

        // 单独的计时器事件处理方法
        private void OnTimerElapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            Debug.WriteLine($"计时器触发，已执行: {elapsedSeconds}秒");

            // 确保在 UI 线程上更新
            if (Application.Current != null && Application.Current.Dispatcher != null)
            {
                Application.Current.Dispatcher.Invoke(() => UpdateExecutionProgress());
            }
            else
            {
                // 备用方案：直接调用（可能在测试环境下）
                UpdateExecutionProgress();
            }
        }


        private void OnExecutionTimerElapsed(object sender, ElapsedEventArgs e)
        {
            try
            {
                Application.Current.Dispatcher.Invoke(() => UpdateExecutionProgress());
            }
            catch (Exception ex)
            {
                WriteDebugLog($"定时器更新失败: {ex.Message}");
            }
        }

        private void UpdateExecutionProgress()
        {
            try
            {
                elapsedSeconds++;
                currentStageElapsedSeconds++;

                // 检查是否需要切换到下一个阶段
                if (currentStageElapsedSeconds >= currentStageDurationSeconds)
                {
                    CurrentStageIndex++;

                    if (CurrentStageIndex < SelectedPresetDetails.Count)
                    {
                        // 重置当前阶段计时器
                        currentStageElapsedSeconds = 0;
                        currentStageDurationSeconds = (int)Math.Ceiling(SelectedPresetDetails[CurrentStageIndex].Duration * 60);

                        // 立即应用新阶段参数
                        var currentStage = SelectedPresetDetails[CurrentStageIndex];

                        if (CurrentPresetType == PresetType.FrequencyIntensity)
                        {
                            // 频率强度型：直接设置参数
                            CurrentFrequency = currentStage.Frequency;
                            CurrentIntensity = currentStage.Intensity;
                            _motorService.CurrentFrequency = currentStage.Frequency;
                            _motorService.CurrentIntensity = currentStage.Intensity;

                            // 更新硬件
                            if (_motorService.Start())
                            {
                                WriteDebugLog($"切换到阶段 {CurrentStageIndex + 1}: 频率={CurrentFrequency}Hz, 强度={CurrentIntensity * 100}%");
                            }
                            else
                            {
                                WriteDebugLog($"切换阶段失败: 阶段 {CurrentStageIndex + 1}");
                                StopAutoProcess();
                                return;
                            }
                        }
                        else // Acceleration类型
                        {
                            // 加速度型：更新目标加速度，保留当前强度让控制循环自然过渡
                            TargetAcc = currentStage.Acceleration;
                            _motorService.CurrentFrequency = GetDefaultFrequency();
                            WriteDebugLog($"切换到阶段 {CurrentStageIndex + 1}: 目标加速度={TargetAcc}g, 频率={_motorService.CurrentFrequency}Hz");
                        }

                        CurrentStage = $"正在执行阶段 {CurrentStageIndex + 1}/{SelectedPresetDetails.Count}";
                    }
                    else
                    {
                        // 所有阶段完成
                        WriteDebugLog("所有阶段执行完成");
                        StopAutoProcess();
                        return;
                    }
                }

                // 更新UI状态
                UpdateProgressUI();
            }
            catch (Exception ex)
            {
                WriteDebugLog($"更新执行进度时出错: {ex.Message}");
                StopAutoProcess();
            }
        }


        private void StartCurrentStage()
        {
            if (CurrentStageIndex >= SelectedPresetDetails.Count) return;

            var currentStageInfo = SelectedPresetDetails[CurrentStageIndex];
            currentStageDurationSeconds = (int)Math.Ceiling(currentStageInfo.Duration * 60);
            currentStageElapsedSeconds = 0;

            if (CurrentPresetType == PresetType.FrequencyIntensity)
            {
                // 频率强度型：直接设置电机参数并启动
                CurrentFrequency = currentStageInfo.Frequency;
                CurrentIntensity = currentStageInfo.Intensity;
                _motorService.CurrentFrequency = currentStageInfo.Frequency;
                _motorService.CurrentIntensity = currentStageInfo.Intensity;

                // 启动电机
                if (_motorService.Start())
                {
                    WriteDebugLog($"电机启动成功: 频率={CurrentFrequency}Hz, 强度={CurrentIntensity}%");
                }
                else
                {
                    WriteDebugLog($"电机启动失败: 频率={CurrentFrequency}Hz, 强度={CurrentIntensity}%");
                    _dialogService.ShowError("电机启动失败，请检查连接！");
                    StopAutoProcess();
                    return;
                }

                CurrentStage = $"正在执行阶段 {CurrentStageIndex + 1}/{SelectedPresetDetails.Count}";
                WriteDebugLog($"开始阶段 {CurrentStageIndex + 1}: 频率={CurrentFrequency}Hz, 强度={CurrentIntensity}%, 时长={currentStageInfo.Duration}分钟");
            }
            else // Acceleration类型
            {
                // 加速度型：设置目标加速度，启动控制循环
                TargetAcc = currentStageInfo.Acceleration;
                _motorService.CurrentIntensity = 0; // 从0开始
                _motorService.CurrentFrequency = GetDefaultFrequency();

                // 启动电机
                if (_motorService.Start())
                {
                    WriteDebugLog($"电机启动成功: 目标加速度={TargetAcc}g");
                    // 启动加速度控制循环
                    _accControlLoopTimer.Start();
                }
                else
                {
                    WriteDebugLog($"电机启动失败: 目标加速度={TargetAcc}g");
                    _dialogService.ShowError("电机启动失败，请检查连接！");
                    StopAutoProcess();
                    return;
                }

                CurrentStage = $"正在执行阶段 {CurrentStageIndex + 1}/{SelectedPresetDetails.Count}";
                WriteDebugLog($"开始阶段 {CurrentStageIndex + 1}: 目标加速度={TargetAcc}g, 时长={currentStageInfo.Duration}分钟");
            }
        }

        private void UpdateProgressUI()
        {
            try
            {
                // 计算剩余时间（总时间 - 已用时间）
                var remainingSeconds = totalDurationSeconds - elapsedSeconds;
                TimeRemaining = TimeSpan.FromSeconds(remainingSeconds).ToString(@"hh\:mm\:ss");

                // 计算阶段剩余时间
                var stageRemaining = currentStageDurationSeconds - currentStageElapsedSeconds;
                var stageRemainingTime = TimeSpan.FromSeconds(stageRemaining).ToString(@"mm\:ss");

                // 更新进度条
                ProgressPercentage = (elapsedSeconds * 100.0) / totalDurationSeconds;

                // 更新总运行时间
                TotalRunTime = TimeSpan.FromSeconds(elapsedSeconds).ToString(@"hh\:mm\:ss");

                // 更新已完成阶段
                CompletedStages = $"{CurrentStageIndex + 1}/{SelectedPresetDetails.Count}";

                CurrentStage = $"阶段 {CurrentStageIndex + 1} (剩余: {stageRemainingTime})";

                

                // 触发UI更新
                RaisePropertyChanged(nameof(TimeRemaining));
                RaisePropertyChanged(nameof(ProgressPercentage));
                RaisePropertyChanged(nameof(TotalRunTime));
                RaisePropertyChanged(nameof(CompletedStages));
                RaisePropertyChanged(nameof(CurrentStage));
                RaisePropertyChanged(nameof(CurrentStageIndex));

                if (CurrentPresetType == PresetType.FrequencyIntensity)
                {
                    RaisePropertyChanged(nameof(CurrentFrequency));
                    RaisePropertyChanged(nameof(CurrentIntensity));
                }
                else // Acceleration类型
                {
                    RaisePropertyChanged(nameof(TargetAcc));
                    RaisePropertyChanged(nameof(ActualAcc));
                    // 在加速度类型下也需要触发当前强度和频率的变更通知
                    RaisePropertyChanged(nameof(CurrentFrequency));
                    RaisePropertyChanged(nameof(CurrentIntensity));
                }
            }
            catch (Exception ex)
            {
                WriteDebugLog($"更新UI状态时出错: {ex.Message}");
            }
        }

        private void StopAutoProcess()
        {
            WriteDebugLog("停止自动执行");

            if (executionTimer != null)
            {
                executionTimer.Stop();
                executionTimer.Dispose();
                executionTimer = null;
            }

            // 停止加速度控制循环
            _accControlLoopTimer?.Stop();

            IsAutoRunning = false;
            CurrentStage = "已停止";
            TimeRemaining = "00:00:00";
            ProgressPercentage = 0;
            TotalRunTime = "00:00:00";
            CompletedStages = "0/0";
            CurrentStageIndex = 0;
            elapsedSeconds = 0;
            totalDurationSeconds = 0;

            // 停止电机
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(false);
            StopSystem();

            // 触发所有相关属性变更通知
            RaisePropertyChanged(nameof(TimeRemaining));
            RaisePropertyChanged(nameof(ProgressPercentage));
            RaisePropertyChanged(nameof(TotalRunTime));
            RaisePropertyChanged(nameof(CompletedStages));
            RaisePropertyChanged(nameof(CurrentStageIndex));

            WriteDebugLog("自动执行已停止");
        }

        #endregion

        #region 电机控制方法
        // 电机控制已通过 IMotorControlService 统一管理，不再在 ViewModel 中直接操作 SerialPort
        #endregion

        #region 系统控制方法

        private void StartSystem()
        {
            IsSystemRunning = true;
            try
            {
                WriteDebugLog("系统启动");

                // 首先设置系统运行状态为true
                
                
                // 然后尝试启动电机
                if (_motorService.Start())
                {
                    WriteDebugLog("系统启动成功");
                }
                else
                {
                    WriteDebugLog("启动电机失败，但系统状态已设置为运行");
                    // 即使电机启动失败，系统状态仍然保持为运行
                    // 这样用户可以重试启动电机而不需要重新启动系统
                }
            }
            catch (Exception ex)
            {
                WriteDebugLog($"启动系统时发生错误: {ex.Message}");
                _dialogService.ShowError($"启动失败: {ex.Message}");
                IsSystemRunning = false;
            }
        }

        private void StopSystem()
        {
            WriteDebugLog("系统停止");
            _motorService.Stop();
            IsSystemRunning = false;

            // 如果自动执行正在运行，也停止自动执行
            if (IsAutoRunning)
            {
                StopAutoProcess();
            }
        }

        #endregion

        #region 设置参数方法（供自动控制使用）

        public void SetFrequency(double frequency)
        {
            _motorService.CurrentFrequency = frequency;
            WriteDebugLog($"设置频率: {frequency} Hz");
        }

        public void SetIntensity(double intensity)
        {
            _motorService.CurrentIntensity = intensity;
            WriteDebugLog($"设置强度: {intensity}");
        }

        public void ApplyParameters()
        {
            if (IsSystemRunning)
            {
                _motorService.Start();
            }
        }

        #endregion

        #region IDisposable 实现

        private double GetDefaultFrequency()
        {
            var freqs = _pollingService.CurrentConfig?.Frequencies;
            if (freqs != null && freqs.Count > 0)
                return freqs[0];
            return 67.5;
        }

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
                    // 清理托管资源
                    updateTimeTimer?.Stop();
                    _accControlLoopTimer?.Stop();
                    executionTimer?.Stop();
                    executionTimer?.Dispose();
                    _dataService.DataReceived -= OnDataReceived;
                    _motorService.PropertyChanged -= OnMotorServicePropertyChanged;
                    StopAutoProcess();
                    _motorService.StopAndDisconnect();
                }

                disposed = true;
            }
        }

        ~AutoRightWidgetViewModel()
        {
            Dispose(false);
        }

        #endregion

        #region Debug日志方法

        
        private void WriteDebugLog(string message)
        {
            //_logger.Debug(message);
            
        }

        #endregion
    }
}
