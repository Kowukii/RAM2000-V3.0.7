using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RAM100_PRISM_2.Models;

namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 加速度数据只读仓储实现，封装 SQLite 查询逻辑
    /// </summary>
    public class AccelerationRepository : IAccelerationRepository
    {
        private readonly string _connectionString;
        private readonly ILogService _logger;
        private readonly ITimeSeriesStore _timeSeriesStore;

        public string DatabasePath { get; }
        public bool DatabaseExists => File.Exists(DatabasePath);

        public AccelerationRepository(ILogService logger, ITimeSeriesStore timeSeriesStore)
        {
            _logger = logger;
            _timeSeriesStore = timeSeriesStore;
            DatabasePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "AccelerationData.db");
            _connectionString = $"Data Source={DatabasePath}";
        }

        public async Task<List<SequenceModel>> GetSequencesAsync()
        {
            var list = new List<SequenceModel>();

            if (!DatabaseExists) return list;

            try
            {
                using var conn = new SqliteConnection(_connectionString);
                await conn.OpenAsync();

                string sql = @"
                    SELECT s.Id, s.StartTime, s.EndTime, s.PresetName, s.StartFrequency, s.StartIntensity,
                           s.Mode, s.MaxCh1, s.MaxCh2, s.MaxCh3, s.MaxCh4, s.RecipeContent
                    FROM DataSequences s
                    ORDER BY s.StartTime DESC";

                using var cmd = new SqliteCommand(sql, conn);
                using var reader = await cmd.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    list.Add(new SequenceModel
                    {
                        Id = reader.GetInt64(0),
                        StartTime = reader.GetString(1),
                        EndTime = reader.IsDBNull(2) ? "未结束" : reader.GetString(2),
                        PresetName = reader.GetString(3),
                        StartFrequency = reader.GetDouble(4),
                        StartIntensity = reader.GetDouble(5),
                        Mode = reader.IsDBNull(6) ? "" : reader.GetString(6),
                        MaxCh1 = reader.IsDBNull(7) ? 0 : reader.GetDouble(7),
                        MaxCh2 = reader.IsDBNull(8) ? 0 : reader.GetDouble(8),
                        MaxCh3 = reader.IsDBNull(9) ? 0 : reader.GetDouble(9),
                        MaxCh4 = reader.IsDBNull(10) ? 0 : reader.GetDouble(10),
                        RecipeContent = reader.IsDBNull(11) ? "" : reader.GetString(11)
                    });
                }

                _logger.Info($"查询到 {list.Count} 个实验序列");
            }
            catch (Exception ex)
            {
                _logger.Error($"加载序列列表异常: {ex.Message}");
            }

            return list;
        }

        public async Task<(List<AccelerationData> data, int total)> GetPagedDataAsync(long sequenceId, int page, int pageSize)
        {
            return await _timeSeriesStore.GetPagedDataAsync(sequenceId, page, pageSize);
        }

        public async Task<List<AccelerationData>> GetSampledDataAsync(long sequenceId, int skipFactor)
        {
            return await _timeSeriesStore.GetSampledDataAsync(sequenceId, skipFactor);
        }

        public async Task<long> GetDataCountAsync(long sequenceId)
        {
            return await _timeSeriesStore.GetDataCountAsync(sequenceId);
        }

        /// <summary>
        /// 兼容读取时间戳，支持 REAL (OADate) 和 TEXT 两种格式
        /// 处理 Microsoft.Data.Sqlite 可能返回 double/long/float/string 等不同类型
        /// </summary>
        internal static DateTime ReadTimestampCompat(SqliteDataReader reader, int ordinal)
        {
            if (reader.IsDBNull(ordinal))
                return DateTime.MinValue;

            var value = reader.GetValue(ordinal);
            return value switch
            {
                double d => DateTime.FromOADate(d),
                long l => DateTime.FromOADate(l),
                float f => DateTime.FromOADate(f),
                decimal dec => DateTime.FromOADate((double)dec),
                string s => double.TryParse(s, out var oa) ? DateTime.FromOADate(oa)
                            : DateTime.TryParse(s, out var ts) ? ts : DateTime.MinValue,
                _ => DateTime.MinValue
            };
        }

        /// <summary>
        /// 读取时间戳为 OADate double（用于图表 X 轴）
        /// </summary>
        internal static double ReadTimestampAsOADate(SqliteDataReader reader, int ordinal)
        {
            if (reader.IsDBNull(ordinal))
                return 0;

            var value = reader.GetValue(ordinal);
            return value switch
            {
                double d => d,
                long l => (double)l,
                float f => (double)f,
                decimal dec => (double)dec,
                string s => double.TryParse(s, out var oa) ? oa
                            : DateTime.TryParse(s, out var ts) ? ts.ToOADate() : 0,
                _ => 0
            };
        }
    }
}
