using System;
using System.Collections.Generic;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 语言服务实现
    /// </summary>
    public class LanguageService : ILanguageService
    {
        private string _currentLanguage = "zh-CN";

        // 中英文翻译字典
        private readonly Dictionary<string, Dictionary<string, string>> _translations;

        public string CurrentLanguage => _currentLanguage;

        public event EventHandler LanguageChanged;

        public LanguageService()
        {
            _translations = new Dictionary<string, Dictionary<string, string>>
            {
                {
                    "zh-CN", new Dictionary<string, string>
                    {
                        // 主页按钮
                        { "ManualOperation", "手动\r\n操作" },
                        { "AutoOperation", "自动\r\n操作" },
                        { "RecipeOperation", "配方\r\n操作" },
                        { "AlarmInfo", "报警\r\n信息" },
                        { "HelpDoc", "帮助\r\n文档" },
                        { "RecipeManagement", "配方\r\n管理" },
                        { "DataQuery", "数据\r\n查询" },
                        { "FeedingAssistant", "加料\r\n助手" },

                        // 主窗口
                        { "Back", "返回" },
                        { "Close", "X" },

                        // 产品名称
                        { "ProductName", "声共振混合一体机" },
                        { "ProductModel", "cRAM2000型" },

                        // 其他通用文本
                        { "Loading", "加载中..." },
                        { "Screenshot", "双击截图" }
                    }
                },
                {
                    "en-US", new Dictionary<string, string>
                    {
                        // 主页按钮
                        { "ManualOperation", "Manual\r\nOperation" },
                        { "AutoOperation", "Auto\r\nOperation" },
                        { "RecipeOperation", "Recipe\r\nOperation" },
                        { "AlarmInfo", "Alarm\r\nInfo" },
                        { "HelpDoc", "Help\r\nDoc" },
                        { "RecipeManagement", "Recipe\r\nMgmt" },
                        { "DataQuery", "Data\r\nQuery" },
                        { "FeedingAssistant", "Feeding\r\nAssistant" },

                        // 主窗口
                        { "Back", "Back" },
                        { "Close", "X" },

                        // 产品名称
                        { "ProductName", "Acoustic Resonance Mixing Machine" },
                        { "ProductModel", "cRAM100" },

                        // 其他通用文本
                        { "Loading", "Loading..." },
                        { "Screenshot", "Double-click to Screenshot" }
                    }
                }
            };
        }

        public void SwitchLanguage(string languageCode)
        {
            if (_currentLanguage != languageCode && _translations.ContainsKey(languageCode))
            {
                _currentLanguage = languageCode;
                LanguageChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public string Translate(string key)
        {
            if (_translations.ContainsKey(_currentLanguage) && _translations[_currentLanguage].ContainsKey(key))
            {
                return _translations[_currentLanguage][key];
            }

            return key; // 如果找不到翻译，返回原键
        }

        /// <summary>
        /// 切换语言（在中文和英文之间切换）
        /// </summary>
        public void ToggleLanguage()
        {
            string newLanguage = _currentLanguage == "zh-CN" ? "en-US" : "zh-CN";
            SwitchLanguage(newLanguage);
        }
    }
}
