using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


namespace RAM100_PRISM_2.Services
{
    /// <summary>
    /// 数据库服务接口，提供数据持久化功能
    /// </summary>
    public interface IDatabaseService : IDisposable
    {
        /// <summary>
        /// 开启一个新序列，返回序列ID
        /// </summary>
        /// <param name="presetName">预设名称</param>
        /// <param name="initialFreq">初始频率</param>
        /// <param name="initialIntensity">初始强度</param>
        /// <param name="saveInterval">保存间隔（1表示全量，10表示1/10采样）</param>
        /// <returns>序列ID</returns>
        long StartNewSequence(string presetName, double initialFreq, double initialIntensity, int saveInterval, string mode = "", string recipeContent = "");

        /// <summary>
        /// 停止当前序列
        /// </summary>
        /// <param name="sequenceId">序列ID</param>
        void StopSequence(long sequenceId);
        void FinalizeSequence(long sequenceId, double maxCh1, double maxCh2, double maxCh3, double maxCh4);

        /// <summary>
        /// 批量写入加速度数据
        /// </summary>
        /// <param name="sequenceId">序列ID</param>
        /// <param name="dataList">加速度数据列表</param>
        void SaveDataBatch(long sequenceId, List<AccelerationData> dataList);

        /// <summary>
        /// 记录系统事件
        /// </summary>
        /// <param name="level">日志级别（INFO, WARN, ERROR, DEBUG）</param>
        /// <param name="message">日志消息</param>
        /// <param name="sequenceId">关联的序列ID（可选）</param>
        void LogEvent(string level, string message, long? sequenceId = null);
    }

    /// <summary>
    /// 数据库服务实现，使用 SQLite 存储加速度数据和系统日志
    /// </summary>
    public class DatabaseService : IDatabaseService, IDisposable
    {
        private readonly string _connectionString;
        private readonly object _dbLock = new object();
        private bool _disposed = false;

        private readonly ILogService _logger;

        /// <summary>
        /// 初始化 DatabaseService 的新实例
        /// </summary>
        /// <param name="logger">日志服务实例</param>
        public DatabaseService(ILogService logger)
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            string dbPath = Path.Combine(folder, "AccelerationData.db");
            _connectionString = $"Data Source={dbPath}";
            InitDatabase();
            _logger = logger;
        }

        /// <summary>
        /// 初始化数据库结构，创建必要的表
        /// </summary>
        private void InitDatabase()
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            // WAL mode: concurrent read/write for better query performance
            using (var pragmaCmd = conn.CreateCommand())
            {
                pragmaCmd.CommandText = "PRAGMA journal_mode=WAL;";
                var walResult = pragmaCmd.ExecuteScalar()?.ToString();
                _logger?.Info($"WAL mode: {walResult}");

                pragmaCmd.CommandText = "PRAGMA synchronous=NORMAL;";
                pragmaCmd.ExecuteNonQuery();

                pragmaCmd.CommandText = "PRAGMA cache_size=-8000;";
                pragmaCmd.ExecuteNonQuery();

                pragmaCmd.CommandText = "PRAGMA busy_timeout=5000;";
                pragmaCmd.ExecuteNonQuery();
            }

            // 获取 SQLite 版本
            string sqliteVersion;
            using (var vCmd = conn.CreateCommand())
            {
                vCmd.CommandText = "SELECT sqlite_version()";
                sqliteVersion = vCmd.ExecuteScalar().ToString();
            }
            _logger?.Info($"SQLite 版本: {sqliteVersion}");

            // 解析主版本号，判断是否支持 INCLUDE 索引（需要 3.27+）
            bool supportsInclude = Version.TryParse(sqliteVersion, out var v) && v.Major >= 3 && v.Minor >= 27;

            // 建表
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS DataSequences (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        StartTime TEXT,
                        EndTime TEXT,
                        PresetName TEXT,
                        StartFrequency REAL,
                        StartIntensity REAL,
                        SaveInterval INTEGER,
                        Mode TEXT DEFAULT '',
                        MaxCh1 REAL DEFAULT 0,
                        MaxCh2 REAL DEFAULT 0,
                        MaxCh3 REAL DEFAULT 0,
                        MaxCh4 REAL DEFAULT 0,
                        RecipeContent TEXT DEFAULT ''
                    );
                    CREATE TABLE IF NOT EXISTS AccelerationData (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        SequenceId INTEGER,
                        Timestamp REAL,
                        CaptureIndex INTEGER,
                        Frequency REAL,
                        Intensity REAL,
                        Ch1 REAL, Ch2 REAL, Ch3 REAL, Ch4 REAL,
                        FOREIGN KEY(SequenceId) REFERENCES DataSequences(Id)
                    );
                    CREATE INDEX IF NOT EXISTS IX_AccelerationData_SequenceId ON AccelerationData(SequenceId);
                    CREATE INDEX IF NOT EXISTS IX_AccelerationData_Seq_Capture ON AccelerationData(SequenceId, CaptureIndex);
                    CREATE TABLE IF NOT EXISTS SystemLogs (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Timestamp TEXT,
                        Level TEXT,
                        Message TEXT,
                        SequenceId INTEGER
                    );";
                cmd.ExecuteNonQuery();
            }

            // 尝试创建覆盖索引（INCLUDE 语法需要 SQLite 3.27+）
            TryCreateCoveringIndex(conn, supportsInclude);

            // ???????
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN Mode TEXT DEFAULT ''"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN MaxCh1 REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN MaxCh2 REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN MaxCh3 REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN MaxCh4 REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE DataSequences ADD COLUMN RecipeContent TEXT DEFAULT ''"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE AccelerationData ADD COLUMN MeasuredFrequency REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
            try { using var mc = conn.CreateCommand(); mc.CommandText = "ALTER TABLE AccelerationData ADD COLUMN AmplitudeMm REAL DEFAULT 0"; mc.ExecuteNonQuery(); } catch { }
        }

        /// <summary>
        /// 尝试创建覆盖索引，根据 SQLite 版本选择不同语法
        /// </summary>
        private void TryCreateCoveringIndex(SqliteConnection conn, bool supportsInclude)
        {
            try
            {
                using var cmd = conn.CreateCommand();
                if (supportsInclude)
                {
                    // SQLite 3.27+: INCLUDE 索引（只包含覆盖列作为非键值）
                    cmd.CommandText = @"
                        CREATE INDEX IF NOT EXISTS IX_AccelerationData_Covering
                        ON AccelerationData(SequenceId, CaptureIndex)
                        INCLUDE(Timestamp, Frequency, Intensity, Ch1, Ch2, Ch3, Ch4)";
                }
                else
                {
                    // 旧版 SQLite: 使用复合索引包含所有列（效果等同但索引更大）
                    cmd.CommandText = @"
                        CREATE INDEX IF NOT EXISTS IX_AccelerationData_Covering
                        ON AccelerationData(SequenceId, CaptureIndex, Timestamp, Frequency, Intensity, Ch1, Ch2, Ch3, Ch4)";
                }
                cmd.ExecuteNonQuery();
                _logger?.Info("覆盖索引创建成功");
            }
            catch (Exception ex)
            {
                // 索引创建失败不影响主流程，只记录日志
                _logger?.Warn($"覆盖索引创建失败: {ex.Message}，查询性能可能略低");
            }
        }

        public long StartNewSequence(string presetName, double freq, double intensity, int saveInterval, string mode = "", string recipeContent = "")
        {
            lock (_dbLock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO DataSequences (StartTime, PresetName, StartFrequency, StartIntensity, SaveInterval, Mode, RecipeContent) 
                    VALUES (@t, @p, @f, @i, @si, @mode, @rc);
                    SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                cmd.Parameters.AddWithValue("@p", presetName ?? "Manual");
                cmd.Parameters.AddWithValue("@f", freq);
                cmd.Parameters.AddWithValue("@i", intensity);
                cmd.Parameters.AddWithValue("@si", saveInterval);
                cmd.Parameters.AddWithValue("@mode", mode ?? "");
                cmd.Parameters.AddWithValue("@rc", recipeContent ?? "");
                return (long)cmd.ExecuteScalar();
            }
        }

        public void StopSequence(long sequenceId)
        {
            lock (_dbLock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE DataSequences SET EndTime = @t WHERE Id = @id";
                cmd.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                cmd.Parameters.AddWithValue("@id", sequenceId);
                cmd.ExecuteNonQuery();
            }
        }

        public void FinalizeSequence(long sequenceId, double maxCh1, double maxCh2, double maxCh3, double maxCh4)
        {
            lock (_dbLock)
            {
                using var conn = new SqliteConnection(_connectionString);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE DataSequences SET MaxCh1=@c1, MaxCh2=@c2, MaxCh3=@c3, MaxCh4=@c4 WHERE Id=@id";
                cmd.Parameters.AddWithValue("@c1", maxCh1);
                cmd.Parameters.AddWithValue("@c2", maxCh2);
                cmd.Parameters.AddWithValue("@c3", maxCh3);
                cmd.Parameters.AddWithValue("@c4", maxCh4);
                cmd.Parameters.AddWithValue("@id", sequenceId);
                cmd.ExecuteNonQuery();
            }
        }

        public void SaveDataBatch(long sequenceId, List<AccelerationData> dataList)
        {
            lock (_dbLock)
            {
                try
                {
                    using var conn = new SqliteConnection(_connectionString);
                    conn.Open();
                    using var trans = conn.BeginTransaction();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"INSERT INTO AccelerationData
                    (SequenceId, Timestamp, CaptureIndex, Frequency, Intensity, Ch1, Ch2, Ch3, Ch4, MeasuredFrequency, AmplitudeMm)
                    VALUES (@sid, @t, @idx, @f, @i, @v1, @v2, @v3, @v4, @mf, @am)";

                    var pSid = cmd.Parameters.Add("@sid", SqliteType.Integer);
                    var pT = cmd.Parameters.Add("@t", SqliteType.Real);
                    var pIdx = cmd.Parameters.Add("@idx", SqliteType.Integer);
                    var pF = cmd.Parameters.Add("@f", SqliteType.Real);
                    var pI = cmd.Parameters.Add("@i", SqliteType.Real);
                    var pV1 = cmd.Parameters.Add("@v1", SqliteType.Real);
                    var pV2 = cmd.Parameters.Add("@v2", SqliteType.Real);
                    var pV3 = cmd.Parameters.Add("@v3", SqliteType.Real);
                    var pV4 = cmd.Parameters.Add("@v4", SqliteType.Real);
                    var pMf = cmd.Parameters.Add("@mf", SqliteType.Real);
                    var pAm = cmd.Parameters.Add("@am", SqliteType.Real);


                    foreach (var d in dataList)
                    {
                        pSid.Value = sequenceId;
                        pT.Value = d.Timestamp.ToOADate(); // 存储为 REAL (OADate double)，加速读取
                        pIdx.Value = d.CaptureIndex;
                        pF.Value = d.Frequency;
                        pI.Value = d.Intensity;
                        pV1.Value = d.Ch1Value; pV2.Value = d.Ch2Value;
                        pV3.Value = d.Ch3Value; pV4.Value = d.Ch4Value;
                        pMf.Value = d.MeasuredFrequency;
                        pAm.Value = d.AmplitudeMm;
                        cmd.ExecuteNonQuery();
                    }
                    trans.Commit();
                }


                catch (Exception ex)
                {
                    // 至少在这里抛出异常或记录
                    _logger.Error($"数据库批量写入失败: {ex.Message}");
                    //System.Diagnostics.Debug.WriteLine($"数据库批量写入失败: {ex.Message}");
                    throw;
                }
            }
        }

        public void LogEvent(string level, string message, long? sequenceId = null)
        {
            // 日志通常量少，直接开启新线程写入，不阻塞主流程
            System.Threading.Tasks.Task.Run(() => {
                lock (_dbLock)
                {
                    using var conn = new SqliteConnection(_connectionString);
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "INSERT INTO SystemLogs (Timestamp, Level, Message, SequenceId) VALUES (@t, @l, @m, @sid)";
                    cmd.Parameters.AddWithValue("@t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                    cmd.Parameters.AddWithValue("@l", level);
                    cmd.Parameters.AddWithValue("@m", message);
                    cmd.Parameters.AddWithValue("@sid", (object)sequenceId ?? DBNull.Value);
                    cmd.ExecuteNonQuery();
                }
            });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _logger?.Info("DatabaseService 已释放");
        }
    }
}
