using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Events;
using RAM100_PRISM_2.Models;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.Utils;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace RAM100_PRISM_2.ViewModels
{
    public class AutoControlViewModel : BindableBase, INavigationAware
    {
        #region 属性和字段

        //private string _currentPresetName = "未选择";
        private PresetFileInfo _selectedPresetFile;
        private string _currentStage = "等待开始";
        private string _timeRemaining = "00:00:00";
        private double _progressPercentage = 0;
        private string _totalRunTime = "00:00:00";
        private string _completedStages = "0/0";
        private string _statusBackground = "#F8F9F9";
    
       
                     
        
                       
        public ObservableCollection<PresetStageInfo> SelectedPresetDetails { get; } = new ObservableCollection<PresetStageInfo>();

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

        private int _targetDuration = 1; // 默认1分钟
        public int TargetDuration
        {
            get => _targetDuration;
            set => SetProperty(ref _targetDuration, value);
        }

        // 关键属性：包装服务的状态
        public bool IsSystemRunning => _motorService.IsRunning;
        public bool IsRunning => _motorService.IsRunning;

        // UI 按钮状态逻辑
        public bool CanStart => !IsSystemRunning && !_isPaused;
        public bool CanStop => IsSystemRunning || _isPaused;

        // 计时逻辑
        private int _totalSeconds;
        private int _elapsedSeconds;
        private System.Timers.Timer _countdownTimer; // 使用 System.Timers.Timer 而不是 DispatcherTimer

        // 频率配置
        private FrequencyConfig _frequencyConfig;
        private List<double> _originalFrequencies = new List<double>(); // 保存原始频率列表

        // 频率轮 polling 相关
        private bool _isFrequencyPolling = false;
        private double _pollingIntensity = 2.0;

        #endregion

        #region 命令

        //================================================================================================================

        private double _targetAcc = 10.0;
        public double TargetAcc { get => _targetAcc; set => SetProperty(ref _targetAcc, value); }

        private double _actualAcc;
        public double ActualAcc { get => _actualAcc; set => SetProperty(ref _actualAcc, value); }


        public double CurrentIntensity
        {
            get => _motorService.CurrentIntensity;
            set
            {
                // 只有当值确实改变时才通知，避免频繁刷新 UI 导致的闪烁
                if (Math.Abs(_motorService.CurrentIntensity - value) > 0.001)
                {
                    _motorService.CurrentIntensity = value;
                    RaisePropertyChanged(nameof(CurrentIntensity)); // 必须通知 UI 更新进度条和文本
                }
            }
        }

        public double CurrentFrequency
        {
            get => _motorService.CurrentFrequency;
            set
            {
                // 只有当值确实改变时才通知，避免频繁刷新 UI 导致的闪烁
                if (Math.Abs(_motorService.CurrentFrequency - value) > 0.001)
                {
                    _motorService.CurrentFrequency = value;
                    RaisePropertyChanged(nameof(CurrentFrequency)); // 必须通知 UI 更新进度条和文本
                }
            }
        }

        private int _selectedSensorCount = 1;
        public int SelectedSensorCount { get => _selectedSensorCount; set => SetProperty(ref _selectedSensorCount, value); }

        

        public DelegateCommand StartCommand { get; }
        public DelegateCommand StopCommand { get; }
        public DelegateCommand PauseCommand { get; }
        public DelegateCommand UpdateTargetCommand { get; }

        private bool _isInternalStarting = false; // 标志：是否是由本页面发起的自动控制
        private bool _isPaused = false; // 标志：是否暂停

        public bool IsPaused
        {
            get => _isPaused;
            set
            {
                if (SetProperty(ref _isPaused, value))
                {
                    PauseCommand.RaiseCanExecuteChanged();
                    StartCommand.RaiseCanExecuteChanged();
                    StopCommand.RaiseCanExecuteChanged();
                }
            }
        }

        #endregion

        #region 构造函数

        private readonly IMotorControlService _motorService;
        private readonly IDataAcquisitionService _dataService;
        private readonly IEventAggregator _eventAggregator;
        private readonly ILogService _logger;
        private readonly IFrequencyPollingService _pollingService;
        private DispatcherTimer _loopTimer;
        private double[] _latestValues = new double[4];

        public AutoControlViewModel(IMotorControlService motorService, IDataAcquisitionService dataService, IEventAggregator eventAggregator, ILogService logService, IFrequencyPollingService pollingService)
        {
            _motorService = motorService;
            _dataService = dataService;
            _eventAggregator = eventAggregator;
            _logger = logService;
            _pollingService = pollingService;

            // 1. 核心：监听服务状态变化
            _motorService.PropertyChanged += OnMotorServicePropertyChanged;

            _motorService.CurrentIntensity = 0;

            // 2. 命令绑定：观察本地包装属性
            StartCommand = new DelegateCommand(ExecuteStart, () => CanStart)
                .ObservesProperty(() => IsSystemRunning)
               ;

            StopCommand = new DelegateCommand(ExecuteStop, () => CanStop)
                .ObservesProperty(() => IsSystemRunning);

            PauseCommand = new DelegateCommand(ExecutePause, CanExecutePause);

            UpdateTargetCommand = new DelegateCommand(ExecuteUpdateTarget, CanExecuteUpdateTarget);

            // ... 初始化定时器 ...
            _loopTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _loopTimer.Tick += ControlLoop;

            _countdownTimer = new System.Timers.Timer(1000);
            _countdownTimer.AutoReset = true;
            _countdownTimer.Elapsed += (s, e) =>
            {
                //_logger.Debug("倒计时定时器触发");
                // 确保在 UI 线程上更新
                if (Application.Current != null && Application.Current.Dispatcher != null)
                {
                    Application.Current.Dispatcher.Invoke(() => UpdateCountdown());
                }
                else
                {
                    // 备用方案
                    UpdateCountdown();
                }
            };

            _dataService.DataReceived += OnDataReceived;

            // 通过服务加载频率配置
            _pollingService.LoadConfig();
            _frequencyConfig = _pollingService.CurrentConfig;
            _originalFrequencies = new List<double>(_frequencyConfig.Frequencies);
            _logger.Info($"保存原始频率列表: [{string.Join(", ", _originalFrequencies)}]Hz");

            // 在构造函数里添加对紧急停机事件的订阅
            EmergencyLogger.Log("AutoControl: subscribing to MotorEmergencyStopEvent");
            _eventAggregator.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Subscribe(() =>
            {
                App.Current.Dispatcher.Invoke(() =>
                {
                    _logger?.Warn("收到紧急停机事件，立即停止电机并清理自动控制状态");
                    EmergencyLogger.Log("AutoControlViewModel: received MotorEmergencyStopEvent");
                    try
                    {
                        // 停止所有本地计时器，防止后续逻辑再次启动电机
                        try { StopLocalTimers(); EmergencyLogger.Log("AutoControl: StopLocalTimers called"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: StopLocalTimers failed: {ex.Message}"); }

                        // 停止倒计时
                        try { _countdownTimer?.Stop(); EmergencyLogger.Log("AutoControl: countdown stopped"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: countdown stop failed: {ex.Message}"); }

                        // 停止控制循环
                        try { _loopTimer?.Stop(); EmergencyLogger.Log("AutoControl: loopTimer stopped"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: loopTimer stop failed: {ex.Message}"); }

                        // 标记为已暂停/停止，避免 CanStart/CanStop 状态异常
                        _isInternalStarting = false;
                        _isPaused = false;

                        // 设置 UI 状态
                        try { CurrentStage = "已紧急停止"; EmergencyLogger.Log("AutoControl: CurrentStage set"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: set CurrentStage failed: {ex.Message}"); }

                        // 立即停止并断开连接
                        try { _motorService.Stop(); EmergencyLogger.Log("AutoControl: motor Stop called"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: Stop failed: {ex.Message}"); }
                        try { _motorService.Disconnect(); EmergencyLogger.Log("AutoControl: motor Disconnect called"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: Disconnect failed: {ex.Message}"); }

                        // 通知数据录制停止
                        try { _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(false); EmergencyLogger.Log("AutoControl: DataRecordingStateEvent published false"); } catch (Exception ex) { EmergencyLogger.Log($"AutoControl: publish DataRecordingStateEvent failed: {ex.Message}"); }

                        // 刷新 UI 相关命令/状态
                        try
                        {
                            RaisePropertyChanged(nameof(IsSystemRunning));
                            RaisePropertyChanged(nameof(IsRunning));
                            StartCommand.RaiseCanExecuteChanged();
                            StopCommand.RaiseCanExecuteChanged();
                            PauseCommand.RaiseCanExecuteChanged();
                            UpdateTargetCommand.RaiseCanExecuteChanged();
                            EmergencyLogger.Log("AutoControl: UI properties refreshed");
                        }
                        catch (Exception ex) { EmergencyLogger.Log($"AutoControl: Refresh UI failed: {ex.Message}"); }

                    }
                    catch (Exception ex) { _logger?.Error("紧急停机处理失败", ex); EmergencyLogger.Log($"AutoControl: handler top-level failed: {ex.Message}"); }
                });
            });
        }

        private void LoadFrequencyConfig()
        {
            _frequencyConfig = _pollingService.LoadConfig();
        }

        private void OnDataReceived(object s, AccelerationData e)
        {
            _latestValues[0] = e.Ch1Value;
            _latestValues[1] = e.Ch2Value;
            _latestValues[2] = e.Ch3Value;
            _latestValues[3] = e.Ch4Value;
            //ActualAcc = AutoControlLogic.CalculateEffectiveAcceleration(_latestValues, SelectedSensorCount);
            ActualAcc = _latestValues[0]; // 仅使用第一个传感器的数据
        }


        #endregion

        #region 方法

        private void UpdateCountdown()
        {
            try
            {
                // 如果暂停，不更新倒计时
                if (_isPaused)
                {
                    return;
                }

                _elapsedSeconds++;

                // 更新 UI 显示
                int remaining = _totalSeconds - _elapsedSeconds;
                if (remaining < 0) remaining = 0;

                TimeRemaining = TimeSpan.FromSeconds(remaining).ToString(@"hh\:mm\:ss");
                TotalRunTime = TimeSpan.FromSeconds(_elapsedSeconds).ToString(@"hh\:mm\:ss");
                ProgressPercentage = Math.Min(100, (_elapsedSeconds * 100.0) / _totalSeconds);

                // 时间到，自动停止
                if (_elapsedSeconds >= _totalSeconds)
                {
                    _logger.Info("定时结束，自动停止设备");
                    ExecuteStop();
                }
            }
            catch (Exception ex)
            {
                _logger.Error("UpdateCountdown异常", ex);
            }
        }
        private void OnMotorServicePropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // 必须在 UI 线程执行更新
            App.Current.Dispatcher.Invoke(() => {
                if (e.PropertyName == nameof(IMotorControlService.IsRunning))
                {
                    _logger.Info($"电机运行状态变化: {_motorService.IsRunning}");
                    RaisePropertyChanged(nameof(IsSystemRunning));
                    RaisePropertyChanged(nameof(IsRunning));
                    RaisePropertyChanged(nameof(CanStart));
                    RaisePropertyChanged(nameof(CanStop));

                    // 强制命令刷新
                    StartCommand.RaiseCanExecuteChanged();
                    StopCommand.RaiseCanExecuteChanged();
                    PauseCommand.RaiseCanExecuteChanged();
                    UpdateTargetCommand.RaiseCanExecuteChanged();

                    StatusBackground = _motorService.IsRunning ? "#E8F5E8" : "#F8F9F9";
                }
                else if (e.PropertyName == nameof(IMotorControlService.CurrentIntensity))
                {
                    // 当服务的 CurrentIntensity 变化时，通知 UI 更新
                    RaisePropertyChanged(nameof(CurrentIntensity));
                }
                else if (e.PropertyName == nameof(IMotorControlService.CurrentFrequency))
                {
                    // 当服务的 CurrentFrequency 变化时，通知 UI 更新
                    RaisePropertyChanged(nameof(CurrentFrequency));
                }
            });
        }

        private void ControlLoop(object sender, EventArgs e)
        {
            // 严格检查：只有在本页面启动，且电机确实在跑时才工作，并且不在暂停状态
            if (!_isInternalStarting || !_motorService.IsRunning || _isPaused)
            {
                _loopTimer.Stop();
                return;
            }

            // 检查频率调整逻辑：当偏离值超过阈值且持续指定时间时，切换到下一个频率
            //CheckFrequencyAdjustment();

            double diff = TargetAcc - ActualAcc;
            double step = AutoControlLogic.GetIntensityIncrement(diff);

            if (Math.Abs(step) > 0.0001)
            {
                _motorService.CurrentIntensity = Math.Clamp(_motorService.CurrentIntensity + step, 0, 55);
                _motorService.UpdateHardware();
            }

            if (ActualAcc > 120)
            {
                _motorService.Stop();
                _logger.Warn($"加速度过高，已紧急停止: {ActualAcc}g");
            }

        }

        private async void ExecuteStart()
        {
            // 每次开始时，从原始频率列表恢复，避免使用被污染的数据
            _frequencyConfig.Frequencies = new List<double>(_originalFrequencies);
            _logger.Info($"ExecuteStart: 恢复原始频率列表=[{string.Join(", ", _frequencyConfig.Frequencies)}]Hz");
            
            ResetTimer(); // 重置计时
            IsPaused = false;

            // 先启动倒计时定时器（即使电机启动失败，倒计时也要开始）
            _isInternalStarting = true;

            _logger.Info($"ExecuteStart: ResetTimer后，频率列表=[{string.Join(", ", _frequencyConfig.Frequencies)}]Hz");

            // 确保定时器已初始化
            if (_countdownTimer == null)
            {
                _countdownTimer = new System.Timers.Timer(1000);
                _countdownTimer.AutoReset = true;
                _countdownTimer.Elapsed += (s, e) =>
                {
                    if (Application.Current != null && Application.Current.Dispatcher != null)
                    {
                        Application.Current.Dispatcher.Invoke(() => UpdateCountdown());
                    }
                    else
                    {
                        UpdateCountdown();
                    }
                };
            }

            // 停止已有的定时器
            if (_countdownTimer != null)
            {
                _countdownTimer.Stop();
                _countdownTimer.Start();
            }

            // 如果配置了多个频率，先进行频率轮询
            if (_frequencyConfig?.Frequencies?.Count > 1)
            {
                await FrequencyPollingAsync();
            }

            // 使用轮询后的最佳频率（如果有轮询）或第一个频率
            if (_frequencyConfig?.Frequencies?.Count > 0)
            {
                _motorService.CurrentFrequency = _frequencyConfig.Frequencies[0];
            }

            if (_motorService.Start())
            {
                // 电机启动成功，启动控制循环
                _loopTimer.Start();
                _dataService.SetExperimentMode("自动模式");
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(true);
                _logger.Info($"自动控制已启动: 目标加速度={TargetAcc}g, 频率={CurrentFrequency}Hz, 时长={TargetDuration}分钟");
            }
            else
            {
                // 电机启动失败，记录日志但继续倒计时
                _logger.Warn("电机启动失败，但倒计时已启动");
            }

            // 立即手动刷新一次按钮状态
            StartCommand.RaiseCanExecuteChanged();
            StopCommand.RaiseCanExecuteChanged();
            PauseCommand.RaiseCanExecuteChanged();
            UpdateTargetCommand.RaiseCanExecuteChanged();
        }

        #region 频率轮询相关方法

        /// <summary>
        /// 频率轮询：委托给 FrequencyPollingService
        /// </summary>
        private async Task FrequencyPollingAsync()
        {
            _isFrequencyPolling = true;
            CurrentStage = "频率轮询中...";

            try
            {
                var orderedFreqs = await _pollingService.PollAsync(_pollingIntensity, () => _latestValues);
                _frequencyConfig.Frequencies = orderedFreqs;
                _logger.Info($"频率顺序已更新: [{string.Join(", ", orderedFreqs)}]Hz");
            }
            catch (Exception ex)
            {
                _logger.Error($"频率轮询异常: {ex.Message}", ex);
            }
            finally
            {
                _isFrequencyPolling = false;
                CurrentStage = "等待开始";
            }
        }

        #endregion

        private void ExecuteStop()
        {
            _logger.Info("自动控制已停止");
            IsPaused = false;
            StopLocalTimers();
            _motorService.CurrentIntensity = 0;
            _motorService.Stop();
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(false);
        }

        private void ExecutePause()
        {
            if (_isPaused)
            {
                // 恢复
                IsPaused = false;

                _countdownTimer?.Start();

                // 重新启动电机
                if (_motorService.Start())
                {
                    _loopTimer?.Start();
                    _dataService.SetExperimentMode("自动模式");
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(true);
                    _logger.Info("自动控制已恢复");
                }

                PauseCommand.RaiseCanExecuteChanged();
                UpdateTargetCommand.RaiseCanExecuteChanged();
            }
            else
            {
                // 暂停
                IsPaused = true;

                _countdownTimer?.Stop();
                _loopTimer?.Stop();
                _motorService.Stop(); // 停止电机

                _logger.Info("自动控制已暂停");
                PauseCommand.RaiseCanExecuteChanged();
                UpdateTargetCommand.RaiseCanExecuteChanged();
            }
        }
        private void ExecuteUpdateTarget()
        {
            if (_isPaused)
            {
                // 恢复
                IsPaused = false;

                _countdownTimer?.Start();

                // 重新启动电机
                if (_motorService.Start())
                {
                    _loopTimer?.Start();
                    _dataService.SetExperimentMode("自动模式");
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(true);
                    _logger.Info("自动控制已恢复");
                }

                PauseCommand.RaiseCanExecuteChanged();
                UpdateTargetCommand.RaiseCanExecuteChanged();
            }
            
            _logger.Info($"ExecuteUpdateTarget: 更新目标加速度为 {TargetAcc}g");

            // 重置计时（复用 ExecuteStart 中的逻辑）
            ResetTimer();
        }

        private void ResetTimer()
        {
            _totalSeconds = TargetDuration * 60;
            _elapsedSeconds = 0;

            // 更新 UI 显示
            int remaining = _totalSeconds;
            TimeRemaining = TimeSpan.FromSeconds(remaining).ToString(@"hh\:mm\:ss");
            TotalRunTime = TimeSpan.FromSeconds(0).ToString(@"hh\:mm\:ss");
            ProgressPercentage = 0;

            _logger.Info($"振动时间已重置: {TargetDuration}分钟");
        }

        private bool CanExecutePause()
        {
            return IsSystemRunning || _isPaused;
        }

        private bool CanExecuteUpdateTarget()
        {
            return IsSystemRunning || _isPaused;
        }

        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            _motorService.ResetToDefaults();
            // 1. 连接电机
            //_motorService.Connect();

            

            // 强制通知所有属性，刷新按钮的可用状态
            RaisePropertyChanged(nameof(IsSystemRunning));
            RaisePropertyChanged(nameof(CanStart));
            RaisePropertyChanged(nameof(CanStop));

            // 重新订阅事件（防止在 NavigatedFrom 中注销后没回来）
            _motorService.PropertyChanged += OnMotorServicePropertyChanged;
            _dataService.DataReceived += OnDataReceived;

            _logger.Info("AutoControl页面已加载");
        }
        private void StopLocalTimers()
        {
            _isInternalStarting = false;
            _loopTimer?.Stop();
            if (_countdownTimer != null)
            {
                _countdownTimer.Stop();
            }
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            _motorService.CurrentIntensity = 0;
            _motorService.Stop();
            _dataService.DataReceived -= OnDataReceived;
            _motorService.PropertyChanged -= OnMotorServicePropertyChanged; // 必须取消监听防止内存泄漏
            StopLocalTimers();
            _logger.Info("AutoControl页面已卸载");
        }
        public bool IsNavigationTarget(NavigationContext navigationContext) => true;
        public void Dispose() { _loopTimer?.Stop(); _motorService.Disconnect(); }

        //================================================================================================================
                      

     #endregion

    }
}
