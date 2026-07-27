using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using PrismDialogService = Prism.Services.Dialogs.IDialogService;
using System;
using System.Windows;
using System.Windows.Threading;
using System.ComponentModel;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.Views;
using System.Windows.Media.Imaging;
using System.IO;
using Prism.Events;
using System.Linq;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.ViewModels
{
    public class MainWindowViewModel : BindableBase
    {
        private string _currentTime;
        private readonly DispatcherTimer _timer;
        private readonly ILanguageService _languageService;
        private readonly IEventAggregator _eventAggregator; // <--- 新增事件聚合器

        // 截图执行前事件
        public event System.EventHandler ScreenshotExecuting;

        public string CurrentTime
        {
            get => _currentTime;
            set => SetProperty(ref _currentTime, value);
        }

        private readonly IRegionManager regionManager;
        private readonly PrismDialogService dialog;
        IRegionNavigationJournal journal;

        private readonly IDataAcquisitionService _dataService; // <--- 新增
        private readonly IMotorControlService _motorService;   // <--- 新增电机服务
        private readonly ILogService _logger;                  // <--- 新增日志服务
        private readonly IRemoteControlService _remoteService; // <--- 远程控制服务

        private string _remoteUrl;
        public string RemoteUrl
        {
            get => _remoteUrl;
            set => SetProperty(ref _remoteUrl, value);
        }

        private bool _isBackButtonVisible;
        private bool _systemInitialized;

        public DelegateCommand OpenACommand { get; private set; }

        public DelegateCommand OpenBCommand { get; private set; }

        public DelegateCommand OpenCCommand { get; private set; }

        public DelegateCommand GoBackCommand { get; private set; }

        public DelegateCommand GoForwardCommand { get; private set; }

        public DelegateCommand OpenEditCommand { get; private set; }

        public DelegateCommand ShutDownCommand { get; private set; }

        public DelegateCommand ScreenshotCommand { get; private set; }

        public DelegateCommand SwitchLanguageCommand { get; private set; }
        public DelegateCommand OpenRemoteCommand { get; private set; }

        private string _title = "RAM Application";
        public string Title
        {
            get { return _title; }
            set { SetProperty(ref _title, value); }
        }

        public bool IsBackButtonVisible
        {
            get { return _isBackButtonVisible; }
            set { SetProperty(ref _isBackButtonVisible, value); }
        }



        public MainWindowViewModel(IRegionManager regionManager, PrismDialogService dialog, IDataAcquisitionService dataService, IMotorControlService motorService, ILogService logger, ILanguageService languageService, IEventAggregator eventAggregator, IRemoteControlService remoteService)
        {

            OpenACommand = new DelegateCommand(OpenA);
            OpenBCommand = new DelegateCommand(OpenB);
            OpenCCommand = new DelegateCommand(OpenC);
            OpenEditCommand = new DelegateCommand(OpenEdit);
            GoBackCommand = new DelegateCommand(GoBack);
            GoForwardCommand = new DelegateCommand(GoForward);

            ShutDownCommand = new DelegateCommand(ShutDown);
            ScreenshotCommand = new DelegateCommand(TakeScreenshot);
            OpenRemoteCommand = new DelegateCommand(OpenRemote);
            SwitchLanguageCommand = new DelegateCommand(() => languageService?.ToggleLanguage());

            this.regionManager = regionManager;
            this.dialog = dialog;
            _languageService = languageService;
            _logger = logger;               // <--- 新增
            _eventAggregator = eventAggregator; // <--- 新增
            _remoteService = remoteService;

            _dataService = dataService;
            _motorService = motorService;   // <--- 新增
            _logger?.Info("MainWindowViewModel 初始化完成，等待窗口加载后启动数据采集系统...");

            // 初始化时间
            UpdateTime();

            // 设置定时器
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += (s, e) => UpdateTime();
            _timer.Start();

            this.regionManager.Regions.CollectionChanged += Regions_CollectionChanged;
            
            _logger?.Info("MainWindowViewModel 完全初始化完成");


        }

        /// <summary>
        /// 由 MainWindow.Loaded 调用，确保 ViewModel 完全就绪后再启动硬件系统。
        /// 避免构造函数中直接启动导致的初始化未完成崩溃。
        /// </summary>
        public void InitializeSystem()
        {
            if (_systemInitialized) return;
            _systemInitialized = true;

            try
            {
                _logger?.Info("开始初始化系统...");
                _dataService.StartSystem();
                _logger?.Info("数据采集系统已启动");

                // 启动远程控制服务
                try
                {
                    _remoteService?.Start();
                    RemoteUrl = _remoteService?.LocalUrl;
                    _logger?.Info($"远程控制服务已启动: {RemoteUrl}");
                }
                catch (Exception ex)
                {
                    _logger?.Warn($"远程控制服务启动失败: {ex.Message}");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error("系统初始化失败，程序可能无法正常工作", ex);
            }
        }

        // 导航完成时的回调：判断当前页面是否是主页
        private void NavigationService_Navigated(object sender, RegionNavigationEventArgs e)
        {
            string viewName = e.Uri.ToString();

            // 如果是 Index 页面，隐藏按钮；否则显示
            if (viewName.Contains("Index"))
            {
                IsBackButtonVisible = false;
            }
            else
            {
                IsBackButtonVisible = true;
            }
        }

        private void Regions_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
            {
                foreach (IRegion region in e.NewItems)
                {
                    // 确保这里的名字和你 XAML 里的 prism:RegionManager.RegionName 一致
                    if (region.Name == "ContentRegion")
                    {
                        // 订阅导航完成事件
                        region.NavigationService.Navigated += NavigationService_Navigated;
                    }
                }
            }
        }

        private void OpenEdit()
        {
            // 导航到SplitMiddleView
            regionManager.RequestNavigate("ContentRegion", "PageSM", arg => {
                journal = arg.Context.NavigationService.Journal;
            });
        }


        private void OpenA() {
            NavigationParameters param = new NavigationParameters();
            param.Add("Value", "Hello");

            //regionManager.RequestNavigate("ContentRegion", 
            //                              "PageManulRun", 
            //                              //param,
            //                              arg =>
            //                              {
            //    journal = arg.Context.NavigationService.Journal;

            //});

            regionManager.RequestNavigate("ContentRegion", $"PageAC?Value=Nice", arg =>
            {
                journal = arg.Context.NavigationService.Journal;

            });
            // 指向ContentRegion区域，将内容设置为PageManulRun
        }

        private void OpenB()
        {
            regionManager.RequestNavigate("ContentRegion", "PageMC", arg =>
            {
                journal = arg.Context.NavigationService.Journal;

            });
        }

        private void OpenC()
        {
            regionManager.RequestNavigate("ContentRegion", "PagePM", arg =>
            {
                journal = arg.Context.NavigationService.Journal;

            });
        }

        private void GoForward()
        {
            // 在返回/主页导航前发布紧急停机事件，确保所有页面（包括自动控制）立即停止电机
            try
            {
                _logger?.Info("发布紧急停机事件以确保所有页面立即响应");
                EmergencyLogger.Log("MainWindow: publishing MotorEmergencyStopEvent");
                _eventAggregator?.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Publish();
                EmergencyLogger.Log("MainWindow: published MotorEmergencyStopEvent");
            }
            catch (Exception ex)
            {
                _logger?.Warn($"发布紧急停机事件失败: {ex.Message}");
                EmergencyLogger.Log($"MainWindow: publish failed: {ex.Message}");
            }
            // Additionally try to directly call OnEmergencyStop on active view models in ContentRegion as a fallback
            try
            {
                var contentRegion = regionManager.Regions["ContentRegion"];
                var activeView = contentRegion.ActiveViews.FirstOrDefault();
                // If the active view is a FrameworkElement (UserControl), its DataContext is the ViewModel
                object candidate = null;
                if (activeView is System.Windows.FrameworkElement fe)
                {
                    candidate = fe.DataContext ?? (object)fe;
                }
                else
                {
                    candidate = activeView;
                }

                if (candidate is RAM100_PRISM_2.Utils.IEmergencyStoppable stoppable)
                {
                    EmergencyLogger.Log("MainWindow: invoking OnEmergencyStop on active view model");
                    stoppable.OnEmergencyStop();
                }
                else
                {
                    EmergencyLogger.Log("MainWindow: active view/dataContext does not implement IEmergencyStoppable");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"MainWindow: direct OnEmergencyStop invocation failed: {ex.Message}");
            }
            try
            {
                _logger?.Info("返回主页，关闭电机...");
                StopMotorSafely();
            }
            catch (Exception ex)
            {
                _logger?.Error("GoForward 电机关闭过程中发生错误", ex);
            }
            regionManager.RequestNavigate("ContentRegion", "PageIndex");
        }

        

        //private void GoBack()
        //{
        //    //regionManager.RequestNavigate("ContentRegion", "PageManulRun");
        //    //journal.GoBack();
        //    if (journal != null && journal.CanGoBack)
        //    {
        //        journal.GoBack();
        //    }
        //}

        private void GoBack()
        {
            // 在返回/主页导航前发布紧急停机事件，确保所有页面（包括自动控制）立即停止电机
            try
            {
                _logger?.Info("发布紧急停机事件以确保所有页面立即响应");
                EmergencyLogger.Log("MainWindow: publishing MotorEmergencyStopEvent");
                _eventAggregator?.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Publish();
                EmergencyLogger.Log("MainWindow: published MotorEmergencyStopEvent");
            }
            catch (Exception ex)
            {
                _logger?.Warn($"发布紧急停机事件失败: {ex.Message}");
                EmergencyLogger.Log($"MainWindow: publish failed: {ex.Message}");
            }
            // Additionally try to directly call OnEmergencyStop on active view models in ContentRegion as a fallback
            try
            {
                var contentRegion = regionManager.Regions["ContentRegion"];
                var activeView = contentRegion.ActiveViews.FirstOrDefault();
                // If the active view is a FrameworkElement (UserControl), its DataContext is the ViewModel
                object candidate = null;
                if (activeView is System.Windows.FrameworkElement fe)
                {
                    candidate = fe.DataContext ?? (object)fe;
                }
                else
                {
                    candidate = activeView;
                }

                if (candidate is RAM100_PRISM_2.Utils.IEmergencyStoppable stoppable)
                {
                    EmergencyLogger.Log("MainWindow: invoking OnEmergencyStop on active view model");
                    stoppable.OnEmergencyStop();
                }
                else
                {
                    EmergencyLogger.Log("MainWindow: active view/dataContext does not implement IEmergencyStoppable");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"MainWindow: direct OnEmergencyStop invocation failed: {ex.Message}");
            }

            try
            {
                _logger?.Info("开始执行返回操作，关闭电机...");
                StopMotorSafely();
            }
            catch (Exception ex)
            {
                _logger?.Error("GoBack 电机关闭过程中发生错误", ex);
            }

            regionManager.RequestNavigate("ContentRegion", "PageIndex");
            _logger?.Info("导航到主页完成");
        }
        private void ShutDown()
        {
            // 在返回/主页导航前发布紧急停机事件，确保所有页面（包括自动控制）立即停止电机
            try
            {
                _logger?.Info("发布紧急停机事件以确保所有页面立即响应");
                EmergencyLogger.Log("MainWindow: publishing MotorEmergencyStopEvent");
                _eventAggregator?.GetEvent<RAM100_PRISM_2.Events.MotorEmergencyStopEvent>()?.Publish();
                EmergencyLogger.Log("MainWindow: published MotorEmergencyStopEvent");
            }
            catch (Exception ex)
            {
                _logger?.Warn($"发布紧急停机事件失败: {ex.Message}");
                EmergencyLogger.Log($"MainWindow: publish failed: {ex.Message}");
            }
            // Additionally try to directly call OnEmergencyStop on active view models in ContentRegion as a fallback
            try
            {
                var contentRegion = regionManager.Regions["ContentRegion"];
                var activeView = contentRegion.ActiveViews.FirstOrDefault();
                // If the active view is a FrameworkElement (UserControl), its DataContext is the ViewModel
                object candidate = null;
                if (activeView is System.Windows.FrameworkElement fe)
                {
                    candidate = fe.DataContext ?? (object)fe;
                }
                else
                {
                    candidate = activeView;
                }

                if (candidate is RAM100_PRISM_2.Utils.IEmergencyStoppable stoppable)
                {
                    EmergencyLogger.Log("MainWindow: invoking OnEmergencyStop on active view model");
                    stoppable.OnEmergencyStop();
                }
                else
                {
                    EmergencyLogger.Log("MainWindow: active view/dataContext does not implement IEmergencyStoppable");
                }
            }
            catch (Exception ex)
            {
                EmergencyLogger.Log($"MainWindow: direct OnEmergencyStop invocation failed: {ex.Message}");
            }

            try
            {
                _logger?.Info("开始执行关机操作，关闭电机...");
                StopMotorSafely();

                if (_dataService != null)
                {
                    _logger?.Info("开始停止数据采集系统...");
                    _dataService.StopSystem();
                    _logger?.Info("数据采集系统已停止");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error("ShutDown 过程中发生错误", ex);
            }

            _logger?.Info("执行应用程序关闭...");
            Application.Current.Shutdown();
        }

        /// <summary>
        /// 安全关闭电机：停止运行并断开连接，所有调用方共享此逻辑
        /// </summary>
        public void ShutdownRemoteService()
        {
            try
            {
                _remoteService?.Stop();
                (_remoteService as IDisposable)?.Dispose();
                _logger?.Info("Remote service disposed on window close");
            }
            catch (Exception ex)
            {
                _logger?.Warn("Remote service shutdown error: " + ex.Message);
            }
        }

        private void StopMotorSafely()
        {
            if (_motorService == null)
            {
                _logger?.Warn("电机服务为空，无法关闭电机");
                return;
            }

            try
            {
                if (_motorService.IsConnected)
                {
                    _logger?.Info($"检测到电机已连接，开始异步关闭流程...");

                    // Fire-and-forget to avoid blocking UI; log results
                    Task.Run(() =>
                    {
                        try
                        {
                            _motorService.StopAndDisconnect();
                            _logger?.Info("电机已成功关闭并断开连接 (后台线程)");
                            EmergencyLogger.Log("MainWindow: StopAndDisconnect completed (background)");
                        }
                        catch (Exception ex)
                        {
                            _logger?.Error("StopAndDisconnect 在后台线程执行失败", ex);
                            EmergencyLogger.Log($"MainWindow: StopAndDisconnect failed: {ex.Message}");
                        }
                    });
                }
                else
                {
                    _logger?.Info("电机当前未连接，无需关闭");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error("StopMotorSafely 发生异常", ex);
                EmergencyLogger.Log($"MainWindow: StopMotorSafely exception: {ex.Message}");
            }
        }
        private void OpenRemote()
        {
            try
            {
                var window = new RemoteControlWindow(_remoteService);
                window.Show();
            }
            catch (Exception ex)
            {
                _logger?.Error("Failed to open remote window: " + ex.Message);
            }
        }

        private void UpdateTime()
        {
            CurrentTime = DateTime.Now.ToString("HH:mm:ss");
        }

        private void TakeScreenshot()
        {
            try
            {
                // 触发闪光动画
                ScreenshotExecuting?.Invoke(this, System.EventArgs.Empty);

                // 获取主窗口
                var mainWindow = Application.Current.MainWindow;
                if (mainWindow == null)
                {
                    _logger?.Warn("无法获取主窗口");
                    return;
                }

                // 创建截图文件夹
                string screenshotDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Screenshots");
                if (!Directory.Exists(screenshotDir))
                {
                    Directory.CreateDirectory(screenshotDir);
                    _logger?.Info($"创建截图文件夹: {screenshotDir}");
                }

                // 生成文件名（使用时间戳）
                string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                string filePath = Path.Combine(screenshotDir, fileName);

                // 截取窗口
                var renderTargetBitmap = new RenderTargetBitmap(
                    (int)mainWindow.ActualWidth,
                    (int)mainWindow.ActualHeight,
                    96, 96,
                    System.Windows.Media.PixelFormats.Pbgra32);

                renderTargetBitmap.Render(mainWindow);

                // 保存为PNG文件
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));

                using (var fileStream = new FileStream(filePath, FileMode.Create))
                {
                    encoder.Save(fileStream);
                }

                _logger?.Info($"截图已保存: {filePath}");
            }
            catch (Exception ex)
            {
                _logger?.Error("截图失败", ex);
            }
        }


    }
}
