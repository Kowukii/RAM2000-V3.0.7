using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace RAM100_PRISM_2.Services
{
    public class LogEntry
    {
        public DateTime Time { get; set; }
        public string Level { get; set; }
        public string Message { get; set; }
        public string Color => Level switch
        {
            "ERROR" => "#ff3b30",
            "WARN"  => "#ff9f0a",
            "OK"    => "#34c759",
            _       => "#1d1d1f"
        };
    }

    public static class RuntimeLogger
    {
        private static readonly object _lock = new();
        public static ObservableCollection<LogEntry> Entries { get; } = new();

        public static void Info(string msg)  => Add("INFO", msg);
        public static void Warn(string msg)  => Add("WARN", msg);
        public static void Error(string msg) => Add("ERROR", msg);
        public static void Ok(string msg)    => Add("OK", msg);

        private static void Add(string level, string msg)
        {
            var entry = new LogEntry { Time = DateTime.Now, Level = level, Message = msg };
            try
            {
                if (System.Windows.Application.Current?.Dispatcher != null)
                    System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
                    {
                        lock (_lock)
                        {
                            Entries.Insert(0, entry);
                            while (Entries.Count > 500) Entries.RemoveAt(Entries.Count - 1);
                        }
                    });
                else
                    lock (_lock) { Entries.Insert(0, entry); while (Entries.Count > 500) Entries.RemoveAt(Entries.Count - 1); }
            }
            catch { }
        }

        public static void Clear()
        {
            try
            {
                if (System.Windows.Application.Current?.Dispatcher != null)
                    System.Windows.Application.Current.Dispatcher.Invoke(() => Entries.Clear());
                else Entries.Clear();
            }
            catch { }
        }
    }
}