using System;
using System.IO;

namespace RAM100_PRISM_2.Services
{
    public static class EmergencyLogger
    {
        private static readonly object _fileLock = new object();
        private static string GetLogPath()
        {
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "emergency.log");
        }

        public static void Log(string message)
        {
            try
            {
                lock (_fileLock)
                {
                    var path = GetLogPath();
                    var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
                    File.AppendAllText(path, line);
                }
            }
            catch
            {
                // Best-effort logging, swallow exceptions to avoid secondary failures
            }
        }
    }
}
