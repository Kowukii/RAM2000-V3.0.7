using System;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 对话框服务接口，解耦 ViewModel 对 MessageBox 的直接依赖
    /// </summary>
    public interface IDialogService
    {
        /// <summary>
        /// 显示信息提示
        /// </summary>
        void ShowInfo(string message, string title = "提示");

        /// <summary>
        /// 显示警告提示
        /// </summary>
        void ShowWarning(string message, string title = "警告");

        /// <summary>
        /// 显示错误提示
        /// </summary>
        void ShowError(string message, string title = "错误");

        /// <summary>
        /// 显示确认对话框，返回用户选择
        /// </summary>
        bool ShowConfirm(string message, string title = "确认");
    }
}
