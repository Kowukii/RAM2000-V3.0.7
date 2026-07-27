using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RAM100_PRISM_2.Models;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 预设文件管理服务实现，负责 JSON 格式预设文件的 CRUD 操作
    /// </summary>
    public class PresetService : IPresetService
    {
        private readonly ILogService _logger;

        public string PresetsDirectory { get; }

        public PresetService(ILogService logger)
        {
            _logger = logger;
            PresetsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
            Directory.CreateDirectory(PresetsDirectory);
        }

        public async Task<List<PresetFileInfo>> GetPresetFilesAsync()
        {
            return await Task.Run(() =>
            {
                var result = new List<PresetFileInfo>();

                try
                {
                    var jsonFiles = Directory.GetFiles(PresetsDirectory, "*.json");

                    foreach (var file in jsonFiles)
                    {
                        try
                        {
                            var preset = JsonConvert.DeserializeObject<DevicePreset>(File.ReadAllText(file));
                            if (preset != null)
                            {
                                if (preset.PresetType == null)
                                    preset.PresetType = PresetType.FrequencyIntensity;

                                result.Add(new PresetFileInfo
                                {
                                    FilePath = file,
                                    Name = preset.Name,
                                    PresetType = preset.PresetType,
                                    TimeSlotCount = preset.PresetType == PresetType.FrequencyIntensity
                                        ? preset.TimeSlots?.Count ?? 0
                                        : preset.AccelerationTimeSlots?.Count ?? 0,
                                    TotalDuration = preset.PresetType == PresetType.FrequencyIntensity
                                        ? (int)Math.Ceiling(preset.TimeSlots?.Sum(ts => ts.Duration) ?? 0)
                                        : (int)Math.Ceiling(preset.AccelerationTimeSlots?.Sum(ts => ts.Duration) ?? 0)
                                });
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.Warn($"加载预设文件失败 {file}: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error($"刷新预设列表失败: {ex.Message}");
                }

                return result;
            });
        }

        public async Task<DevicePreset> LoadPresetAsync(string filePath)
        {
            return await Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(filePath))
                    {
                        _logger.Warn($"预设文件不存在: {filePath}");
                        return null;
                    }

                    var json = File.ReadAllText(filePath);
                    var preset = JsonConvert.DeserializeObject<DevicePreset>(json);

                    if (preset != null && preset.PresetType == null)
                        preset.PresetType = PresetType.FrequencyIntensity;

                    return preset;
                }
                catch (Exception ex)
                {
                    _logger.Error($"加载预设详情失败: {ex.Message}");
                    return null;
                }
            });
        }

        public async Task SavePresetAsync(string filePath, DevicePreset preset)
        {
            await Task.Run(() =>
            {
                try
                {
                    var json = JsonConvert.SerializeObject(preset, Formatting.Indented);
                    File.WriteAllText(filePath, json);
                }
                catch (Exception ex)
                {
                    _logger.Error($"保存预设失败: {ex.Message}");
                    throw;
                }
            });
        }

        public async Task DeletePresetAsync(string filePath)
        {
            await Task.Run(() =>
            {
                try
                {
                    if (File.Exists(filePath))
                        File.Delete(filePath);
                }
                catch (Exception ex)
                {
                    _logger.Error($"删除预设失败: {ex.Message}");
                    throw;
                }
            });
        }
    }
}
