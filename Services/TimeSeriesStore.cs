using DuckDB.NET.Data;
using RAM100_PRISM_2.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace RAM100_PRISM_2.Services
{
    public interface ITimeSeriesStore : IDisposable
    {
        void InitDatabase();
        void MigrateFromSqlite(string sqliteDbPath);
        void SaveBatch(long sequenceId, List<AccelerationData> dataList);
        Task<List<AccelerationData>> GetSampledDataAsync(long sequenceId, int skipFactor);
        Task<(List<AccelerationData> data, int total)> GetPagedDataAsync(long sequenceId, int page, int pageSize);
        Task<long> GetDataCountAsync(long sequenceId);
    }

    public class TimeSeriesStore : ITimeSeriesStore
    {
        private readonly string _dbPath;
        private readonly ILogService _logger;
        private bool _disposed;
        private bool _initialized;

        public TimeSeriesStore(ILogService logger)
        {
            _logger = logger;
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            _dbPath = Path.Combine(folder, "AccelerationData.duckdb");
        }

        public void InitDatabase()
        {
            if (_initialized) return;
            using var conn = new DuckDBConnection("Data Source=" + _dbPath);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS AccelerationData (
                    SequenceId BIGINT,
                    Timestamp DOUBLE,
                    CaptureIndex BIGINT,
                    Frequency DOUBLE,
                    Intensity DOUBLE,
                    Ch1 DOUBLE,
                    Ch2 DOUBLE,
                    Ch3 DOUBLE,
                    Ch4 DOUBLE,
                    MeasuredFrequency DOUBLE DEFAULT 0,
                    AmplitudeMm DOUBLE DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS idx_accel_seq_capture
                    ON AccelerationData(SequenceId, CaptureIndex);
            ";
            cmd.ExecuteNonQuery();
            _logger?.Info("DuckDB time-series store initialized");
            _initialized = true;
        }

        public void MigrateFromSqlite(string sqliteDbPath)
        {
            var markerFile = _dbPath + ".migrated";
            if (File.Exists(markerFile))
            {
                _logger?.Info("DuckDB migration marker found, skipping");
                return;
            }

            if (!File.Exists(sqliteDbPath))
            {
                _logger?.Info("SQLite DB not found, no migration needed");
                File.WriteAllText(markerFile, DateTime.Now.ToString("O"));
                return;
            }

            try
            {
                _logger?.Info("Starting data migration from SQLite to DuckDB...");
                using var sqliteConn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + sqliteDbPath);
                sqliteConn.Open();

                long totalCount;
                using (var countCmd = sqliteConn.CreateCommand())
                {
                    countCmd.CommandText = "SELECT COUNT(*) FROM AccelerationData";
                    totalCount = (long)countCmd.ExecuteScalar();
                }

                if (totalCount == 0)
                {
                    _logger?.Info("No data to migrate");
                    File.WriteAllText(markerFile, DateTime.Now.ToString("O"));
                    return;
                }

                _logger?.Info($"Migrating {totalCount} rows...");

                using var duckConn = new DuckDBConnection("Data Source=" + _dbPath);
                duckConn.Open();
                using var trans = duckConn.BeginTransaction();
                using var appender = duckConn.CreateAppender("AccelerationData");

                using var readCmd = sqliteConn.CreateCommand();
                readCmd.CommandText = "SELECT SequenceId, Timestamp, CaptureIndex, Frequency, Intensity, Ch1, Ch2, Ch3, Ch4, 0, 0 FROM AccelerationData ORDER BY SequenceId, CaptureIndex";

                using var reader = readCmd.ExecuteReader();
                long migrated = 0;
                var batchStart = DateTime.Now;

                while (reader.Read())
                {
                    var row = appender.CreateRow();
                    row.AppendValue(reader.GetInt64(0));
                    row.AppendValue(reader.IsDBNull(1) ? 0.0 : reader.GetDouble(1));
                    row.AppendValue(reader.GetInt64(2));
                    row.AppendValue(reader.IsDBNull(3) ? 0.0 : reader.GetDouble(3));
                    row.AppendValue(reader.IsDBNull(4) ? 0.0 : reader.GetDouble(4));
                    row.AppendValue(reader.IsDBNull(5) ? 0.0 : reader.GetDouble(5));
                    row.AppendValue(reader.IsDBNull(6) ? 0.0 : reader.GetDouble(6));
                    row.AppendValue(reader.IsDBNull(7) ? 0.0 : reader.GetDouble(7));
                    row.AppendValue(reader.IsDBNull(8) ? 0.0 : reader.GetDouble(8));
                    row.EndRow();
                    migrated++;

                    if (migrated % 100000 == 0)
                    {
                        var elapsed = (DateTime.Now - batchStart).TotalSeconds;
                        _logger?.Info($"Migrated {migrated}/{totalCount} ({migrated * 100.0 / totalCount:F1}%, {migrated / elapsed:F0} rows/s)");
                    }
                }

                trans.Commit();
                File.WriteAllText(markerFile, DateTime.Now.ToString("O"));
                _logger?.Info($"Migration complete: {migrated} rows migrated to DuckDB");
            }
            catch (Exception ex)
            {
                _logger?.Error($"Migration failed: {ex.Message}. Will retry on next startup.");
            }
        }

        public void SaveBatch(long sequenceId, List<AccelerationData> dataList)
        {
            if (!_initialized) { InitDatabase(); _initialized = true; }
            using var conn = new DuckDBConnection("Data Source=" + _dbPath);
            conn.Open();
            using var trans = conn.BeginTransaction();
            using var appender = conn.CreateAppender("AccelerationData");

            foreach (var d in dataList)
            {
                var row = appender.CreateRow();
                row.AppendValue((long)sequenceId);
                row.AppendValue(d.Timestamp.ToOADate());
                row.AppendValue((long)d.CaptureIndex);
                row.AppendValue(d.Frequency);
                row.AppendValue(d.Intensity);
                row.AppendValue(d.Ch1Value);
                row.AppendValue(d.Ch2Value);
                row.AppendValue(d.Ch3Value);
                row.AppendValue(d.Ch4Value);
                row.AppendValue(d.MeasuredFrequency);
                row.AppendValue(d.AmplitudeMm);
                row.EndRow();
            }
            trans.Commit();
        }

        public async Task<(List<AccelerationData> data, int total)> GetPagedDataAsync(
            long sequenceId, int page, int pageSize)
        {
            if (!_initialized) { InitDatabase(); _initialized = true; }
            var data = new List<AccelerationData>(pageSize);
            int total = 0;

            using var conn = new DuckDBConnection("Data Source=" + _dbPath);
            await conn.OpenAsync();

            var offset = (page - 1) * pageSize;

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT Timestamp, CaptureIndex, Frequency, Intensity, Ch1, Ch2, Ch3, Ch4,
                       MeasuredFrequency, AmplitudeMm,
                       COUNT(*) OVER() as TotalCount
                FROM AccelerationData
                WHERE SequenceId = $sid
                ORDER BY CaptureIndex ASC
                LIMIT $limit OFFSET $offset";
            cmd.Parameters.Add(new DuckDBParameter("sid", sequenceId));
            cmd.Parameters.Add(new DuckDBParameter("limit", pageSize));
            cmd.Parameters.Add(new DuckDBParameter("offset", offset));

            using var reader = await cmd.ExecuteReaderAsync();
            bool gotTotal = false;

            while (await reader.ReadAsync())
            {
                if (!gotTotal)
                {
                    total = reader.GetInt32(10);
                    gotTotal = true;
                }

                data.Add(new AccelerationData
                {
                    Timestamp = DateTime.FromOADate(reader.GetDouble(0)),
                    CaptureIndex = reader.GetInt64(1),
                    Frequency = reader.GetDouble(2),
                    Intensity = reader.GetDouble(3),
                    Ch1Value = reader.GetDouble(4),
                    Ch2Value = reader.GetDouble(5),
                    Ch3Value = reader.GetDouble(6),
                    Ch4Value = reader.GetDouble(7),
                    MeasuredFrequency = reader.GetDouble(8),
                    AmplitudeMm = reader.GetDouble(9)
                });
            }

            if (!gotTotal)
            {
                using var countCmd = conn.CreateCommand();
                countCmd.CommandText = "SELECT COUNT(*) FROM AccelerationData WHERE SequenceId = $sid";
                countCmd.Parameters.Add(new DuckDBParameter("sid", sequenceId));
                total = (int)(long)(await countCmd.ExecuteScalarAsync())!;
            }

            return (data, total);
        }

        public async Task<List<AccelerationData>> GetSampledDataAsync(long sequenceId, int skipFactor)
        {
            if (!_initialized) { InitDatabase(); _initialized = true; }
            var data = new List<AccelerationData>();

            using var conn = new DuckDBConnection("Data Source=" + _dbPath);
            await conn.OpenAsync();

            string sql;
            if (skipFactor <= 1)
            {
                sql = @"SELECT Timestamp, Ch1, Ch2, Ch3, Ch4, CaptureIndex 
                        FROM AccelerationData 
                        WHERE SequenceId = $sid 
                        ORDER BY CaptureIndex ASC";
            }
            else
            {
                sql = @"SELECT Timestamp, Ch1, Ch2, Ch3, Ch4, CaptureIndex 
                        FROM (
                            SELECT *, ROW_NUMBER() OVER (ORDER BY CaptureIndex) AS rn
                            FROM AccelerationData
                            WHERE SequenceId = $sid
                        ) sub
                        WHERE (rn - 1) % $skip = 0
                        ORDER BY CaptureIndex ASC";
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.Add(new DuckDBParameter("sid", sequenceId));
            if (skipFactor > 1)
                cmd.Parameters.Add(new DuckDBParameter("skip", skipFactor));

            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                data.Add(new AccelerationData
                {
                    Timestamp = DateTime.FromOADate(reader.GetDouble(0)),
                    Ch1Value = reader.GetDouble(1),
                    Ch2Value = reader.GetDouble(2),
                    Ch3Value = reader.GetDouble(3),
                    Ch4Value = reader.GetDouble(4),
                    CaptureIndex = reader.GetInt64(5)
                });
            }

            return data;
        }

        public async Task<long> GetDataCountAsync(long sequenceId)
        {
            if (!_initialized) { InitDatabase(); _initialized = true; }
            using var conn = new DuckDBConnection("Data Source=" + _dbPath);
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM AccelerationData WHERE SequenceId = $sid";
            cmd.Parameters.Add(new DuckDBParameter("sid", sequenceId));
            return (long)(await cmd.ExecuteScalarAsync())!;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
            }
        }
    }
}