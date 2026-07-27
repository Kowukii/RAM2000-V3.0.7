using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace RAM100_PRISM_2.ViewModels
{

    public class SplitMiddleViewViewModel : BindableBase, INavigationAware
    {
        private readonly IRegionManager _regionManager;
        private readonly IMotorControlService _motorService;
        private readonly ILogService _logService;

        private bool _isInitialized;
        private bool _isNavigating;

        public SplitMiddleViewViewModel(IRegionManager regionManager, IMotorControlService motorService, ILogService logService)
        {
            _regionManager = regionManager ?? throw new ArgumentNullException(nameof(regionManager), "IRegionManager未正确注入，请检查Prism容器配置");
            _motorService = motorService ?? throw new ArgumentNullException(nameof(motorService), "IMotorControlService未正确注入，请检查Prism容器配置");
            _logService = logService ?? throw new ArgumentNullException(nameof(logService), "ILogService未正确注入，请检查Prism容器配置");
        }

        public void OnNavigatedTo(NavigationContext navigationContext)
        {
            if (_regionManager == null || _isNavigating) return;

            try
            {
                _isNavigating = true;

                var leftView = navigationContext.Parameters["LeftView"] as string ?? "PageAcc";
                var rightView = navigationContext.Parameters["RightView"] as string ?? "PageMRW";

                _regionManager.RequestNavigate("ContentRegionLeft", leftView);
                _regionManager.RequestNavigate("ContentRegionRight", rightView);

                _isInitialized = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"导航失败: {ex.Message}");
            }
            finally
            {
                _isNavigating = false;
            }
        }

        public bool IsNavigationTarget(NavigationContext navigationContext)
        {
            return true;
        }

        public void OnNavigatedFrom(NavigationContext navigationContext)
        {
            try
            {
                _logService?.Info("SplitMiddleViewViewModel 离开页面，检查电机状态...");

                if (_motorService != null && _motorService.IsConnected)
                {
                    _logService?.Info($"检测到电机已连接，开始关闭流程...");
                    _logService?.Info($"执行电机停止操作: {DateTime.Now:HH:mm:ss.fff}");
                    _motorService.Stop();
                    _logService?.Info($"电机停止操作完成");

                    _logService?.Info($"执行电机关闭连接操作: {DateTime.Now:HH:mm:ss.fff}");
                    _motorService.Disconnect();
                    _logService?.Info($"电机关闭连接操作完成");

                    _logService?.Info("电机已成功关闭并断开连接");
                }
                else
                {
                    _logService?.Info("电机当前未连接，无需关闭");
                }
            }
            catch (Exception ex)
            {
                _logService?.Error("SplitMiddleViewViewModel OnNavigatedFrom 电机关闭过程中发生错误", ex);
            }
        }
    }
}
