using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Events;
using RAM100_PRISM_2.Events;
using RAM100_PRISM_2.Services;
using System;
using System.Windows.Input;

namespace RAM100_PRISM_2.ViewModels
{
    public class ManulRightWidgetViewModel : BindableBase, INavigationAware, IDisposable, RAM100_PRISM_2.Utils.IEmergencyStoppable
    {
        private readonly IMotorControlService _motorService;
        private readonly IEventAggregator _eventAggregator;
        private readonly IFrequencyPollingService _pollingService;
        private readonly IDataAcquisitionService _dataService;
        private System.Windows.Threading.DispatcherTimer _clockTimer;

        public ManulRightWidgetViewModel(IMotorControlService motorService, IEventAggregator eventAggregator, IFrequencyPollingService pollingService, IDataAcquisitionService dataService)
        {
            _motorService = motorService;
            _eventAggregator = eventAggregator;
            _pollingService = pollingService;
            _dataService = dataService;
            _pollingService.LoadConfig();

            EmergencyLogger.Log("ManulRightWidget: constructor called");

            // Subscribe to global emergency stop events
            try
            {
                _eventAggregator?.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Subscribe(() =>
                {
                    // Ensure UI thread invocation
                    System.Windows.Application.Current.Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            EmergencyLogger.Log("ManulRightWidget: received MotorEmergencyStopEvent");
                            _motorService.Stop();
                            _motorService.StopAndDisconnect();
                        }
                        catch (Exception ex) { EmergencyLogger.Log($"ManulRightWidget: emergency handler failed: {ex.Message}"); }
                    });
                }, Prism.Events.ThreadOption.UIThread, true);
                EmergencyLogger.Log("ManulRightWidget: subscribed to MotorEmergencyStopEvent");
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"ManulRightWidget: subscribe failed: {ex.Message}");
            }

            // 初始化显示值
            _motorService.CurrentIntensity = 1;
            var freqs = _pollingService.CurrentConfig?.Frequencies;
            _motorService.CurrentFrequency = (freqs != null && freqs.Count > 0) ? freqs[0] : 67.5;
            TargetIntensity = _motorService.CurrentIntensity;
            TargetFrequency = _motorService.CurrentFrequency;

            // 命令绑定
            StartCommand = new DelegateCommand(ExecuteStart, () => !_motorService.IsRunning).ObservesProperty(() => IsSystemRunning);
            StopCommand = new DelegateCommand(ExecuteStop, () => _motorService.IsRunning).ObservesProperty(() => IsSystemRunning);

            // 应用频率命令：只有在运行时才能点击
            ApplyFrequencyCommand = new DelegateCommand(() => {
                _motorService.CurrentFrequency = TargetFrequency;
                _motorService.UpdateHardware();
            }, () => IsSystemRunning) // 条件：必须在运行中
            .ObservesProperty(() => IsSystemRunning); // 观察属性：当运行状态改变时自动刷新按钮状态

            // 应用强度命令：只有在运行时才能点击
            ApplyIntensityCommand = new DelegateCommand(() => {
                _motorService.CurrentIntensity = TargetIntensity;
                _motorService.UpdateHardware();
            }, () => IsSystemRunning) // 条件：必须在运行中
            .ObservesProperty(() => IsSystemRunning);

            ZeroIntensityCommand = new DelegateCommand(() => {
                TargetIntensity = 0;
                _motorService.CurrentIntensity = TargetIntensity;
                _motorService.Stop();
            });

            IncreaseFrequencyCommand = new DelegateCommand(() => TargetFrequency = Math.Round(TargetFrequency + FrequencyStep, 2));
            DecreaseFrequencyCommand = new DelegateCommand(() => TargetFrequency = Math.Max(0, Math.Round(TargetFrequency - FrequencyStep, 2)));

            IncreaseIntensityCommand = new DelegateCommand(() => TargetIntensity = Math.Round(TargetIntensity + IntensityStep, 2));
            DecreaseIntensityCommand = new DelegateCommand(() => TargetIntensity = Math.Max(0, Math.Round(TargetIntensity - IntensityStep, 2)));


            // 监听服务状态，同步 UI 上的 Current 显示和按钮状态
            _motorService.PropertyChanged += (s, e) =>
            {
                RaisePropertyChanged(nameof(IsSystemRunning));
                RaisePropertyChanged(nameof(CurrentFrequency));
                RaisePropertyChanged(nameof(CurrentIntensity));
            };

            _clockTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (s, e) => CurrentTime = DateTime.Now.ToString("HH:mm:ss");
            _clockTimer.Start();
        }

        #region 属性
        private double _targetIntensity;
        public double TargetIntensity { get => _targetIntensity; set => SetProperty(ref _targetIntensity, value); }
        public double CurrentIntensity => _motorService.CurrentIntensity;
        public double IntensityStep { get; set; } = 0.5;

        private double _targetFrequency;
        public double TargetFrequency { get => _targetFrequency; set => SetProperty(ref _targetFrequency, value); }                
        public double CurrentFrequency => _motorService.CurrentFrequency;
        
        public double FrequencyStep { get; set; } = 0.1;

        public bool IsSystemRunning => _motorService.IsRunning;
        private string _currentTime;
        public string CurrentTime { get => _currentTime; set => SetProperty(ref _currentTime, value); }
        #endregion

        #region 命令
        public ICommand StartCommand { get; }
        public ICommand StopCommand { get; }
        public ICommand ApplyIntensityCommand { get; }
        public ICommand ApplyFrequencyCommand { get; }
        public ICommand ZeroIntensityCommand { get; }
        public ICommand IncreaseIntensityCommand { get; }
        public ICommand DecreaseIntensityCommand { get; }
        public ICommand IncreaseFrequencyCommand { get; }
        public ICommand DecreaseFrequencyCommand { get; }
        #endregion

        private async void ExecuteStart()
        {
            _motorService.CurrentFrequency = TargetFrequency;
            _motorService.CurrentIntensity = TargetIntensity;

            await System.Threading.Tasks.Task.Run(() =>
            {
                if (_motorService.Start())
                {
                    _dataService.SetExperimentMode("手动模式");
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(true);
                }
            });
        }

        private async void ExecuteStop()
        {
            await System.Threading.Tasks.Task.Run(() =>
            {
                _motorService.Stop();
            });
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(false);
            RaisePropertyChanged(nameof(IsSystemRunning));
        }

        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            if (_motorService.IsConnected)
            {
                // 连接后，将目标值初始化为硬件当前值，确保 UI 一致
                TargetFrequency = _motorService.CurrentFrequency;
                TargetIntensity = _motorService.CurrentIntensity;
            }
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            _motorService.StopAndDisconnect();
            _eventAggregator.GetEvent<DataRecordingStateEvent>().Publish(false);
        }
        
        // Direct emergency stop invocation
        public void OnEmergencyStop()
        {
            try
            {
                EmergencyLogger.Log("ManulRightWidget: OnEmergencyStop invoked directly");
                _motorService.Stop();
                _motorService?.StopAndDisconnect();
            }
            catch (Exception ex) { EmergencyLogger.Log($"ManulRightWidget: OnEmergencyStop failed: {ex.Message}"); }
        }

        public bool IsNavigationTarget(NavigationContext navigationContext) => false;
        public void Dispose() { _clockTimer?.Stop(); _motorService.StopAndDisconnect(); }
    }
}