using System;
using NLog;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 日志服务接口，提供分级日志记录功能
    /// </summary>
    public interface ILogService
    {
        /// <summary>
        /// 记录信息级别日志
        /// </summary>
        /// <param name="message">日志消息</param>
        void Info(string message);

        /// <summary>
        /// 记录错误级别日志
        /// </summary>
        /// <param name="message">日志消息</param>
        /// <param name="ex">异常对象（可选）</param>
        void Error(string message, Exception ex = null);

        /// <summary>
        /// 记录警告级别日志
        /// </summary>
        /// <param name="message">日志消息</param>
        void Warn(string message);

        /// <summary>
        /// 记录调试级别日志
        /// </summary>
        /// <param name="message">日志消息</param>
        void Debug(string message);
    }

    /// <summary>
    /// 日志服务实现，基于 NLog 框架
    /// </summary>
    public class LogService : ILogService, IDisposable
    {
        private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// 初始化 LogService，加载 NLog 配置
        /// </summary>
        public LogService()
        {
            // 确保 DebugLogs 目录存在
            var logDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DebugLogs");
            if (!System.IO.Directory.Exists(logDir))
                System.IO.Directory.CreateDirectory(logDir);

            // NLog.config 由程序集根目录自动加载
            LogManager.Configuration = new NLog.Config.XmlLoggingConfiguration(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NLog.config"));

            _logger.Info("日志服务已初始化 (NLog)");
        }

        /// <summary>
        /// 记录信息级别日志
        /// </summary>
        public void Info(string message) => _logger.Info(message);

        /// <summary>
        /// 记录调试级别日志
        /// </summary>
        public void Debug(string message) => _logger.Debug(message);

        /// <summary>
        /// 记录警告级别日志
        /// </summary>
        public void Warn(string message) => _logger.Warn(message);

        /// <summary>
        /// 记录错误级别日志
        /// </summary>
        public void Error(string message, Exception ex = null)
        {
            if (ex != null)
                _logger.Error(ex, message);
            else
                _logger.Error(message);
        }

        /// <summary>
        /// 释放日志服务资源
        /// </summary>
        public void Dispose()
        {
            LogManager.Shutdown();
        }
    }
}
