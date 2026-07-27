using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.ComponentModel;

namespace RAM100_PRISM_2.Models
{
    // 配方类型枚举
    public enum PresetType
    {
        FrequencyIntensity,  // 频率+强度型
        Acceleration         // 加速度型
    }

    public class PresetFileInfo
    {
        public string FilePath { get; set; }
        public string Name { get; set; }
        public PresetType? PresetType { get; set; }
        public int TimeSlotCount { get; set; }
        public int TotalDuration { get; set; } // 总时长（分钟）

        public override string ToString() => Name;

        public override bool Equals(object obj)
        {
            return obj is PresetFileInfo other &&
                   FilePath == other.FilePath &&
                   Name == other.Name;
        }

        public override int GetHashCode()
        {
            // 使用传统的哈希码组合方法代替 HashCode.Combine
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (FilePath?.GetHashCode() ?? 0);
                hash = hash * 31 + (Name?.GetHashCode() ?? 0);
                return hash;
            }
        }
    }

    public class PresetStageInfo
    {
        public int Index { get; set; }
        public double Duration { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
        public double Acceleration { get; set; }
        public string Description { get; set; }
    }

    public class DevicePreset : INotifyPropertyChanged
    {
        private string _name;
        private ObservableCollection<TimeSlot> _timeSlots;
        private ObservableCollection<AccelerationTimeSlot> _accelerationTimeSlots;
        private PresetType? _presetType;

        public string Name
        {
            get => _name;
            set
            {
                _name = value;
                OnPropertyChanged();
            }
        }

        public PresetType? PresetType
        {
            get => _presetType;
            set
            {
                _presetType = value;
                OnPropertyChanged();
            }
        }

        // 频率强度型的时间段
        public ObservableCollection<TimeSlot> TimeSlots
        {
            get => _timeSlots;
            set
            {
                _timeSlots = value;
                OnPropertyChanged();
            }
        }

        // 加速度型的时间段
        public ObservableCollection<AccelerationTimeSlot> AccelerationTimeSlots
        {
            get => _accelerationTimeSlots;
            set
            {
                _accelerationTimeSlots = value;
                OnPropertyChanged();
            }
        }

        public DevicePreset()
        {
            // 使用全局命名空间限定符避免与属性名冲突
            this.PresetType = RAM100_PRISM_2.Models.PresetType.FrequencyIntensity;
            TimeSlots = new ObservableCollection<TimeSlot>();
            AccelerationTimeSlots = new ObservableCollection<AccelerationTimeSlot>();
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class TimeSlot
    {
        public double Duration { get; set; }
        public double Frequency { get; set; }
        public double Intensity { get; set; }
    }

    public class AccelerationTimeSlot
    {
        public double Duration { get; set; }
        public double Acceleration { get; set; }
    }
}
