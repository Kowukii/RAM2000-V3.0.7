using Newtonsoft.Json;
using RAM100_PRISM_2.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 棰戠巼閰嶇疆妯″瀷
    /// </summary>
    public class FrequencyConfig
    {
        public List<double> Frequencies { get; set; } = new List<double>();
        public double DeviationThreshold { get; set; } = 5.0;
        public int CheckDurationSeconds { get; set; } = 5;
    }

    /// <summary>
    /// 棰戠巼娴嬭瘯缁撴灉
    /// </summary>
    public class FrequencyResult
    {
        public double Frequency { get; set; }
        public double AverageAcceleration { get; set; }
        public double MaxAcceleration { get; set; }
        public List<double> Samples { get; set; } = new List<double>();
    }

    /// <summary>
    /// 棰戠巼杞鏈嶅姟鎺ュ彛
    /// </summary>
    public interface IFrequencyPollingService
    {
        /// <summary>
        /// 鎵ц棰戠巼杞锛氬湪缁欏畾寮哄害涓嬫祴璇曞悇棰戠巼鐨勫姞閫熷害鍊硷紝閫夋嫨鏈€浣抽鐜?        /// </summary>
        /// <param name="pollingIntensity">杞浣跨敤鐨勫己搴?/param>
        /// <param name="getLatestAccValues">鑾峰彇褰撳墠鍔犻€熷害鍊肩殑濮旀墭</param>
        /// <returns>鎸夊姞閫熷害鎺掑簭鍚庣殑棰戠巼鍒楄〃</returns>
        Task<List<double>> PollAsync(double pollingIntensity, Func<double[]> getLatestAccValues);

        /// <summary>
        /// 鍔犺浇棰戠巼閰嶇疆
        /// </summary>
        FrequencyConfig LoadConfig();

        /// <summary>
        /// 鑾峰彇/璁剧疆褰撳墠棰戠巼閰嶇疆
        /// </summary>
        FrequencyConfig CurrentConfig { get; }
    }

    /// <summary>
    /// 棰戠巼杞鏈嶅姟瀹炵幇
    /// </summary>
    public class FrequencyPollingService : IFrequencyPollingService
    {
        private readonly IMotorControlService _motorService;
        private readonly ILogService _logger;
        private FrequencyConfig _config;

        private const int SamplesPerFrequency = 5;
        private const int StabilizeDelayMs = 500;
        private const int TimeoutMs = 3000;

        public FrequencyConfig CurrentConfig => _config;

        public FrequencyPollingService(IMotorControlService motorService, ILogService logger)
        {
            _motorService = motorService;
            _logger = logger;
        }

        public FrequencyConfig LoadConfig()
        {
            _config = new FrequencyConfig();
            string configPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "FrequencyConfig.json");
            try
            {
                if (System.IO.File.Exists(configPath))
                {
                    string json = System.IO.File.ReadAllText(configPath);
                    _logger.Info($"鍔犺浇棰戠巼閰嶇疆鏂囦欢: {json}");
                    _config = JsonConvert.DeserializeObject<FrequencyConfig>(json) ?? new FrequencyConfig();
                    _logger.Info($"鍔犺浇鍚庨鐜囧垪琛?[{string.Join(", ", _config.Frequencies)}]Hz");
                }
                else
                {
                    string json = JsonConvert.SerializeObject(_config, Formatting.Indented);
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(configPath));
                    System.IO.File.WriteAllText(configPath, json);
                    _logger.Info($"鍒涘缓榛樿棰戠巼閰嶇疆: {json}");
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"鍔犺浇棰戠巼閰嶇疆澶辫触: {ex.Message}", ex);
                _config = new FrequencyConfig();
            }
            return _config;
        }

        public async Task<List<double>> PollAsync(double pollingIntensity, Func<double[]> getLatestAccValues)
        {
            if (_config?.Frequencies == null || _config.Frequencies.Count == 0)
            {
                _logger.Warn("娌℃湁閰嶇疆棰戠巼鍒楄〃锛岃烦杩囪疆璇?");
                return _config?.Frequencies ?? new List<double>();
            }

            var results = new List<FrequencyResult>();
            var uniqueFreqs = _config.Frequencies.Distinct().ToList();
            _logger.Info($"寮€濮嬮鐜囪疆璇? 寮哄害={pollingIntensity}, 鍘婚噸棰戠巼=[{string.Join(", ", uniqueFreqs)}]Hz");

            try
            {
                if (!_motorService.Start())
                {
                    _logger.Error("鐢垫満鍚姩澶辫触锛屾棤娉曡繘琛岄鐜囪疆璇?");
                    return _config.Frequencies;
                }

                for (int i = 0; i < _config.Frequencies.Count; i++)
                {
                    double testFreq = _config.Frequencies[i];
                    _motorService.CurrentFrequency = testFreq;
                    _motorService.CurrentIntensity = pollingIntensity;
                    _motorService.UpdateHardware();

                    _logger.Info($"娴嬭瘯棰戠巼 {testFreq}Hz ({i + 1}/{_config.Frequencies.Count})");

                    await Task.Delay(StabilizeDelayMs);

                    // 閲囬泦鏍锋湰
                    var samples = new List<double>();
                    for (int s = 0; s < SamplesPerFrequency; s++)
                    {
                        await Task.Delay(100);
                        var accValues = getLatestAccValues();
                        if (accValues != null && accValues.Length > 0)
                            samples.Add(accValues[0]);
                    }

                    if (samples.Count > 0)
                    {
                        double avgAcc = samples.Average();
                        double maxAcc = samples.Max();
                        results.Add(new FrequencyResult
                        {
                            Frequency = testFreq,
                            AverageAcceleration = avgAcc,
                            MaxAcceleration = maxAcc,
                            Samples = samples
                        });
                        _logger.Info($"棰戠巼 {testFreq}Hz: 骞冲潎={avgAcc:F2}g, 鏈€澶?{maxAcc:F2}g");
                    }
                    else
                    {
                        _logger.Warn($"棰戠巼 {testFreq}Hz 鏃犳湁鏁堟暟鎹?");
                    }
                }

                // 鎸夊姞閫熷害鎺掑簭
                if (results.Count > 0)
                {
                    var best = results.OrderByDescending(r => r.AverageAcceleration).First();
                    _logger.Info($"鏈€浣抽鐜? {best.Frequency}Hz (骞冲潎={best.AverageAcceleration:F2}g)");

                    var orderedFreqs = uniqueFreqs.OrderByDescending(f =>
                    {
                        var r = results.FirstOrDefault(r => Math.Abs(r.Frequency - f) < 0.01);
                        return r?.AverageAcceleration ?? 0;
                    }).ToList();

                    return orderedFreqs;
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"棰戠巼杞寮傚父: {ex.Message}", ex);
            }
            finally
            {
                _motorService.Stop();
            }

            return _config.Frequencies;
        }
    }
}
