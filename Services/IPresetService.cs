using System.Collections.Generic;
using System.Threading.Tasks;
using RAM100_PRISM_2.Models;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 预设文件管理服务接口，提供预设的加载、保存、列表和删除功能
    /// </summary>
    public interface IPresetService
    {
        /// <summary>预设文件目录路径</summary>
        string PresetsDirectory { get; }

        /// <summary>获取所有可用的预设文件信息</summary>
        Task<List<PresetFileInfo>> GetPresetFilesAsync();

        /// <summary>根据文件路径加载预设数据</summary>
        Task<DevicePreset> LoadPresetAsync(string filePath);

        /// <summary>保存预设数据到指定文件路径</summary>
        Task SavePresetAsync(string filePath, DevicePreset preset);

        /// <summary>删除指定路径的预设文件</summary>
        Task DeletePresetAsync(string filePath);
    }
}
