using Prism.DryIoc;
using Prism.Events;
using Prism.Ioc;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.ViewModels;
using RAM100_PRISM_2.Views;
using System.Windows;
using System.Windows.Controls;

namespace RAM100_PRISM_2
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : PrismApplication
    {
        protected override Window CreateShell()
        {
            return Container.Resolve<MainWindow>();
        }

        protected override void RegisterTypes(IContainerRegistry containerRegistry)
        {
            // 核心服务（单例）
            containerRegistry.RegisterSingleton<IDatabaseService, DatabaseService>();
            containerRegistry.RegisterSingleton<ILogService, LogService>();
            containerRegistry.RegisterSingleton<IMotorControlService, MotorControlService>();
            containerRegistry.RegisterSingleton<IDataAcquisitionService, DataAcquisitionService>();
            containerRegistry.RegisterSingleton<IEventAggregator, EventAggregator>();
            containerRegistry.RegisterSingleton<ILanguageService, LanguageService>();
            containerRegistry.RegisterSingleton<IFrequencyPollingService, FrequencyPollingService>();
            containerRegistry.RegisterSingleton<IDialogService, DialogService>();

            // 新增服务（改进 A）
            containerRegistry.RegisterSingleton<IPresetService, PresetService>();
            containerRegistry.Register<IAccelerationRepository, AccelerationRepository>();
            containerRegistry.RegisterSingleton<ITimeSeriesStore, TimeSeriesStore>();
            containerRegistry.RegisterSingleton<IRemoteControlService, RemoteControlService>();


            // 导航注册
            containerRegistry.RegisterForNavigation<ViewA>("PageManulRun");
            containerRegistry.RegisterForNavigation<ViewB>("PageAutoRun");
            containerRegistry.RegisterForNavigation<Index>("PageIndex");

            containerRegistry.RegisterForNavigation<SpView>("PageSp");
            containerRegistry.RegisterForNavigation<ManulControl, ManulControlViewModel>("PageMC");
            containerRegistry.RegisterForNavigation<PresetManager>("PagePM");

            containerRegistry.RegisterForNavigation<SplitMiddleView, SplitMiddleViewViewModel>("PageSM");
            containerRegistry.RegisterForNavigation<ManulRightWidget, ManulRightWidgetViewModel>("PageMRW");
            containerRegistry.RegisterForNavigation<AutoRightWidget, AutoRightWidgetViewModel>("PageARW");
            containerRegistry.RegisterForNavigation<acceDataView, accDataViewModel>("PageAcc");
            containerRegistry.RegisterDialog<MsgView, MsgViewModel>("Question");

            containerRegistry.RegisterForNavigation<DirectionPDF>("PageDirection");
            containerRegistry.RegisterForNavigation<ToolPage>("PageTool");
            containerRegistry.RegisterForNavigation<DatabaseReaderView, DatabaseReaderViewModel>("Pagedb");

            containerRegistry.RegisterForNavigation<LogAnalyzerView, LogAnalyzerViewModel>("PageLA");

            containerRegistry.RegisterForNavigation<NiDirectView>("PageNI");
            containerRegistry.RegisterForNavigation<AutoControl, AutoControlViewModel>("PageAC");
        }

        protected override void OnInitialized()
        {
            base.OnInitialized();

            // 获取 PRISM 区域管理器，用于导航
            var regionManager = Container.Resolve<IRegionManager>();
            // 初始化 DuckDB 时序数据库
            try
            {
                var ts = Container.Resolve<ITimeSeriesStore>();
                ts.InitDatabase();
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DuckDB init failed: {ex.Message}");
            }
            // 启动时导航到 Index 页面，填充 ContentRegion
            RuntimeLogger.Info("系统启动完成");
            regionManager.RequestNavigate("ContentRegion", "PageIndex");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { var remote = Container.Resolve<IRemoteControlService>(); remote?.Stop(); (remote as System.IDisposable)?.Dispose(); } catch { }
            RuntimeLogger.Info("系统关闭");
            try { var log = Container.Resolve<ILogService>(); (log as System.IDisposable)?.Dispose(); } catch { }
            base.OnExit(e);
        }

        protected override void ConfigureViewModelLocator()
        {
            base.ConfigureViewModelLocator();

            // 如果需要手动关联不符合命名规则的View和ViewModel，可以在这里添加
            // 例如：ViewModelLocationProvider.Register<CustomView, CustomViewModel>();

            // 注意：使用containerRegistry.RegisterForNavigation<View, ViewModel>()时，
            // Prism会自动处理ViewModel的创建和绑定，不需要在这里手动注册
        }

    }


}

