using System;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Commands;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;
using RAM100_PRISM_2.ViewModels;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            // 在窗口加载完成后订阅事件
            this.Loaded += MainWindow_Loaded;
            this.Closing += MainWindow_Closing;
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try
            {
                if (DataContext is MainWindowViewModel vm)
                {
                    vm.ShutdownRemoteService();
                }
            }
            catch { }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            // 订阅 ViewModel 事件
            SubscribeToViewModel();

            // ViewModel 完全初始化后，启动数据采集系统
            if (DataContext is MainWindowViewModel vm)
            {
                vm.InitializeSystem();
            }

            // 同时订阅 DataContext 变化事件
            this.DataContextChanged += MainWindow_DataContextChanged;
        }

        private void SubscribeToViewModel()
        {
            if (this.DataContext is MainWindowViewModel viewModel)
            {
                // 先取消订阅避免重复
                viewModel.ScreenshotExecuting -= OnScreenshotExecuting;
                viewModel.ScreenshotExecuting += OnScreenshotExecuting;
                System.Diagnostics.Debug.WriteLine("ScreenshotExecuting 事件订阅成功");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"订阅失败，DataContext 类型: {this.DataContext?.GetType().Name}");
            }
        }

        private void MainWindow_DataContextChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
        {
            // 旧 ViewModel 取消订阅
            if (e.OldValue is MainWindowViewModel oldViewModel)
            {
                oldViewModel.ScreenshotExecuting -= OnScreenshotExecuting;
            }

            // 新 ViewModel 订阅
            if (e.NewValue is MainWindowViewModel newViewModel)
            {
                newViewModel.ScreenshotExecuting += OnScreenshotExecuting;
            }
        }

        /// <summary>
        /// 触发截图闪光动画
        /// </summary>
        private void OnScreenshotExecuting(object sender, System.EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("截图闪光事件触发");

            try
            {
                if (FindResource("ScreenshotFlashStoryboard") is Storyboard storyboard)
                {
                    System.Diagnostics.Debug.WriteLine("正在执行闪光动画...");
                    storyboard.Begin();
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("找不到 ScreenshotFlashStoryboard 资源");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"闪光动画执行失败: {ex.Message}");
            }
        }



        // ==================== Shutdown overlay ====================
        private DispatcherTimer _shutdownTimer;
        private DateTime _shutdownStart;
        private bool _shutdownActive;

        private int _shutdownClickCount;
        private DispatcherTimer _shutdownClickTimer;

        private void ShutdownArea_Click(object sender, RoutedEventArgs e)
        {
            _shutdownClickCount++;
            if (_shutdownClickCount == 1)
            {
                _shutdownClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _shutdownClickTimer.Tick += (s, args) =>
                {
                    _shutdownClickTimer.Stop();
                    if (_shutdownClickCount == 1)
                    {
                        // Single click: show overlay
                        ShutdownOverlay.Visibility = Visibility.Visible;
                        _shutdownActive = false;
                        ShutdownText.Text = "长按关机";
                        ShutdownRing.StrokeDashArray = null;
                    }
                    else if (_shutdownClickCount >= 2)
                    {
                        // Double click: direct shutdown
                        if (DataContext is MainWindowViewModel vm)
                            vm.ShutDownCommand?.Execute();
                    }
                    _shutdownClickCount = 0;
                };
                _shutdownClickTimer.Start();
            }
        }

                private void ShutdownOverlay_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(ShutdownOverlay);
            var cx = ShutdownOverlay.ActualWidth / 2;
            var cy = ShutdownOverlay.ActualHeight / 2;
            var dist = Math.Sqrt((pos.X - cx) * (pos.X - cx) + (pos.Y - cy) * (pos.Y - cy));
            if (dist <= 80)
                StartShutdownCountdown();
            else
                ShutdownOverlay.Visibility = Visibility.Collapsed;
        }

        private void ShutdownOverlay_PreviewMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_shutdownActive)
            {
                StopShutdownTimer();
                ShutdownOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void StartShutdownCountdown()
        {
            if (_shutdownActive) return;
            _shutdownActive = true;
            _shutdownStart = DateTime.Now;

            // Set up ring: full circumference
            var circumference = 2 * Math.PI * 65; // radius = 65 (130/2)
            ShutdownRing.StrokeDashArray = new DoubleCollection(new[] { circumference, circumference });
            ShutdownRing.StrokeDashOffset = circumference;

            ShutdownText.Text = "松手取消";

            _shutdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _shutdownTimer.Tick += ShutdownTimer_Tick;
            _shutdownTimer.Start();
        }

        private void ShutdownTimer_Tick(object sender, EventArgs e)
        {
            var elapsed = (DateTime.Now - _shutdownStart).TotalSeconds;
            var progress = Math.Min(elapsed / 3.0, 1.0);
            var circumference = 2 * Math.PI * 65;
            ShutdownRing.StrokeDashOffset = circumference * (1 - progress);

            if (elapsed >= 3.0)
            {
                StopShutdownTimer();
                ShutdownText.Text = "关机中...";
                ExecuteShutdown();
            }
        }

        private void StopShutdownTimer()
        {
            _shutdownTimer?.Stop();
            _shutdownTimer = null;
            _shutdownActive = false;
        }

        private void ExecuteShutdown()
        {
            try
            {
                Process.Start("shutdown", "/s /t 0");
            }
            catch
            {
                Process.Start("shutdown", "/s /t 5");
            }
        }


        protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == System.Windows.Input.Key.Escape && ShutdownOverlay.Visibility == Visibility.Visible)
            {
                StopShutdownTimer();
                ShutdownOverlay.Visibility = Visibility.Collapsed;
            }
        }
    }
}
