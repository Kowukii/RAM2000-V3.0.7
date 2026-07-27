using System;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Commands;
using System.Windows;
using System.Windows.Media.Animation;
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


    }
}
