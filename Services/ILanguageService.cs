using System;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 语言服务接口
    /// </summary>
    public interface ILanguageService
    {
        /// <summary>
        /// 当前语言（zh-CN 或 en-US）
        /// </summary>
        string CurrentLanguage { get; }

        /// <summary>
        /// 切换语言事件
        /// </summary>
        event EventHandler LanguageChanged;

        /// <summary>
        /// 切换到指定语言
        /// </summary>
        void SwitchLanguage(string languageCode);

        /// <summary>
        /// 切换语言（在中文和英文之间切换）
        /// </summary>
        void ToggleLanguage();

        /// <summary>
        /// 获取指定键的翻译文本
        /// </summary>
        string Translate(string key);
    }
}
