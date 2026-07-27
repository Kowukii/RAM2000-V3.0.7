using Newtonsoft.Json;
using Prism.Commands;
using RAM100_PRISM_2.Base;
using RAM100_PRISM_2.Models;
using RAM100_PRISM_2.ViewModels;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;



namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// PresetManager.xaml 的交互逻辑
    /// </summary>
    /// 
    /// <summary>
    /// IndexConverter
    /// </summary>
    public class IndexConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // 如果获取到的是整数，就 +1 返回
            if (value is int index)
            {
                return index + 1;
            }
            return "";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// PresetTypeToVisibilityConverter - 根据配方类型返回可见性
    /// </summary>
    public class PresetTypeToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is PresetType currentType && parameter is string targetTypeStr)
            {
                PresetType targetTypeEnum;
                if (Enum.TryParse(targetTypeStr, out targetTypeEnum))
                {
                    return currentType == targetTypeEnum ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public partial class PresetManager : UserControl, INotifyPropertyChanged
    {

        public PresetManager()
        {
            InitializeComponent();
            DataContext = this;

            // 初始化命令
            
            NewPresetCommand = new RelayCommand(NewPreset);
            DeletePresetCommand = new RelayCommand(DeletePreset, CanDeletePreset);
            AddTimeSlotCommand = new RelayCommand(AddTimeSlot, CanAddTimeSlot);
            DeleteTimeSlotCommand = new RelayCommand(DeleteTimeSlot, CanDeleteTimeSlot);
            SavePresetCommand = new RelayCommand(SavePreset, CanSavePreset);
            LoadPresetCommand = new RelayCommand(LoadPreset);
            ApplyPresetCommand = new RelayCommand(ApplyPreset, CanApplyPreset);
            RefreshPresetsCommand = new RelayCommand(RefreshPresets);

            // 初始化预设列表
            Presets = new ObservableCollection<DevicePreset>();

            // 绑定选择变化事件
            this.Loaded += (s, e) =>
            {
                if (PresetListBox != null)
                {
                    PresetListBox.SelectionChanged += (s, e) => OnPropertyChanged(nameof(IsPresetSelected));
                }

                if (TimeSlotsGrid != null)
                {
                    TimeSlotsGrid.SelectionChanged += (s, e) =>
                    {
                        SelectedTimeSlot = TimeSlotsGrid.SelectedItem as TimeSlot;
                        OnPropertyChanged(nameof(IsTimeSlotSelected));
                    };
                }

                // 初始化ComboBox选择
                if (SelectedPreset != null)
                {
                    SetComboBoxSelection((PresetType)SelectedPreset.PresetType);
                }

                RefreshPresets();
            };
        }

        private ObservableCollection<DevicePreset> _presets;
        public ObservableCollection<DevicePreset> Presets
        {
            get => _presets;
            set
            {
                _presets = value;
                OnPropertyChanged();
            }
        }

        private DevicePreset _selectedPreset;
        public DevicePreset SelectedPreset
        {
            get => _selectedPreset;
            set
            {
                _selectedPreset = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsPresetSelected));

                // 更新ComboBox选择
                if (_selectedPreset != null)
                {
                    SetComboBoxSelection((PresetType)_selectedPreset.PresetType);
                }
            }
        }

        private void SetComboBoxSelection(PresetType presetType)
        {
            var comboBox = this.FindName("PresetTypeComboBox") as System.Windows.Controls.ComboBox;
            if (comboBox != null)
            {
                foreach (ComboBoxItem item in comboBox.Items)
                {
                    if (item.Tag is string tag && tag == presetType.ToString())
                    {
                        comboBox.SelectedItem = item;
                        break;
                    }
                }
            }
        }

        private void OnPresetTypeSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (SelectedPreset != null)
            {
                var comboBox = sender as System.Windows.Controls.ComboBox;
                if (comboBox?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
                {
                    if (Enum.TryParse<PresetType>(tag, out var newType))
                    {
                        SelectedPreset.PresetType = newType;
                    }
                }
            }
        }

        private TimeSlot _selectedTimeSlot;
        public TimeSlot SelectedTimeSlot
        {
            get => _selectedTimeSlot;
            set
            {
                _selectedTimeSlot = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsTimeSlotSelected));
            }
        }

        private AccelerationTimeSlot _selectedAccelerationTimeSlot;
        public AccelerationTimeSlot SelectedAccelerationTimeSlot
        {
            get => _selectedAccelerationTimeSlot;
            set
            {
                _selectedAccelerationTimeSlot = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsTimeSlotSelected));
            }
        }

        public bool IsPresetSelected => SelectedPreset != null;
        public bool IsTimeSlotSelected => SelectedTimeSlot != null || SelectedAccelerationTimeSlot != null;

        public ICommand NewPresetCommand { get; }
        public ICommand DeletePresetCommand { get; }
        public ICommand AddTimeSlotCommand { get; }
        public ICommand DeleteTimeSlotCommand { get; }
        public ICommand SavePresetCommand { get; }
        public ICommand LoadPresetCommand { get; }
        public ICommand ApplyPresetCommand { get; }

        public ICommand RefreshPresetsCommand { get; }
        // 刷新预设列表

        private void TimeSlotsGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            // 设置行号（从1开始）
            e.Row.Header = (e.Row.GetIndex() + 1).ToString();
        }

        private void UpdateRowIndices()
        {
            if (TimeSlotsGrid == null) return;

            // 使用 Dispatcher 确保在 UI 渲染完成后执行，否则可能获取不到行容器
            Application.Current.Dispatcher.InvokeAsync(() =>
            {
                // 遍历集合中的每一项
                for (int i = 0; i < TimeSlotsGrid.Items.Count; i++)
                {
                    // 获取该项对应的 DataGridRow
                    var row = TimeSlotsGrid.ItemContainerGenerator.ContainerFromIndex(i) as DataGridRow;
                    if (row != null)
                    {
                        // 强制更新 Tag，这会自动触发 XAML 中的绑定更新
                        row.Tag = (i + 1).ToString();
                    }
                }
            }, System.Windows.Threading.DispatcherPriority.Background);
        }

        private void TimeSlotGrid_UnloadingRow(object sender, DataGridRowEventArgs e)
        {
            // 当行被从视图中移除时触发
        }
        

        // 修改 AddTimeSlot 方法，添加刷新逻辑
        private void AddTimeSlot(object parameter)
        {
            if (SelectedPreset != null)
            {
                if (SelectedPreset.PresetType == PresetType.FrequencyIntensity)
                {
                    var newSlot = new TimeSlot
                    {
                        Duration = 5,
                        Frequency = 60,
                        Intensity = 0.01
                    };
                    SelectedPreset.TimeSlots.Add(newSlot);
                    SelectedTimeSlot = newSlot;
                }
                else // Acceleration类型
                {
                    var newSlot = new AccelerationTimeSlot
                    {
                        Duration = 5,
                        Acceleration = 1.0
                    };
                    SelectedPreset.AccelerationTimeSlots.Add(newSlot);
                    SelectedAccelerationTimeSlot = newSlot;
                }

                // 调用刷新方法
                UpdateRowIndices();
            }
        }

        // 修改 DeleteTimeSlot 方法，添加刷新逻辑（这里非常重要！）
        private void DeleteTimeSlot(object parameter)
        {
            if (SelectedPreset != null)
            {
                if (SelectedPreset.PresetType == PresetType.FrequencyIntensity && SelectedTimeSlot != null)
                {
                    SelectedPreset.TimeSlots.Remove(SelectedTimeSlot);
                    SelectedTimeSlot = SelectedPreset.TimeSlots.FirstOrDefault();
                }
                else if (SelectedPreset.PresetType == PresetType.Acceleration && SelectedAccelerationTimeSlot != null)
                {
                    SelectedPreset.AccelerationTimeSlots.Remove(SelectedAccelerationTimeSlot);
                    SelectedAccelerationTimeSlot = SelectedPreset.AccelerationTimeSlots.FirstOrDefault();
                }

                // 调用刷新方法 (删除最为关键，不刷新会导致序号断层)
                UpdateRowIndices();
            }
        }


        private void RefreshPresets(object parameter = null)
        {
            try
            {
                Presets.Clear();
                // 构建presets文件夹路径
                string presetsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
                // 确保文件夹存在
                Directory.CreateDirectory(presetsFolder);
                // 获取当前目录下的所有JSON预设文件
                var presetFiles = Directory.GetFiles(presetsFolder, "*.json");

                foreach (var file in presetFiles)
                {
                    try
                    {
                        var json = File.ReadAllText(file);
                        var preset = JsonConvert.DeserializeObject<DevicePreset>(json);

                        if (preset != null)
                        {
                            // 确保TimeSlots不为null
                            preset.TimeSlots = preset.TimeSlots ?? new ObservableCollection<TimeSlot>();
                            // 确保AccelerationTimeSlots不为null
                            preset.AccelerationTimeSlots = preset.AccelerationTimeSlots ?? new ObservableCollection<AccelerationTimeSlot>();
                            // 确保PresetType有默认值
                            if (preset.PresetType == null)
                                preset.PresetType = PresetType.FrequencyIntensity;
                            Presets.Add(preset);
                        }
                    }
                    catch (Exception)
                    {
                        // 跳过无法解析的文件
                    }
                }

                if (Presets.Any())
                {
                    SelectedPreset = Presets.First();
                }
                if (SelectedPreset != null)
                {
                    UpdateRowIndices();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载预设时出错: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private void NewPreset(object parameter)
        {
            var newPreset = new DevicePreset
            {
                Name = $"预设 {Presets.Count + 1}",
                TimeSlots = new ObservableCollection<TimeSlot>()
            };
            Presets.Add(newPreset);
            SelectedPreset = newPreset;
        }

        private bool CanDeletePreset(object parameter) => IsPresetSelected;

        private void DeletePreset(object parameter)
        {
            if (SelectedPreset != null)
            {
                // 1. 弹出确认对话框（可选，建议保留）
                var result = MessageBox.Show($"确定要永久删除预设 \"{SelectedPreset.Name}\" 吗？",
                                             "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    try
                    {
                        // 2. 构建文件路径 (保持与 SavePreset 中的逻辑一致)
                        string presetsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
                        string fileName = $"{SelectedPreset.Name}.json";
                        string filePath = Path.Combine(presetsFolder, fileName);

                        // 3. 如果文件存在，从磁盘删除
                        if (File.Exists(filePath))
                        {
                            File.Delete(filePath);
                        }

                        // 4. 从 UI 列表集合中移除
                        Presets.Remove(SelectedPreset);

                        // 5. 重新设置当前选中的预设
                        SelectedPreset = Presets.FirstOrDefault();

                        // 提示删除成功（可选）
                        // MessageBox.Show("预设已从磁盘删除。");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"无法删除物理文件: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private bool CanAddTimeSlot(object parameter) => IsPresetSelected;

       

        private bool CanDeleteTimeSlot(object parameter) => IsTimeSlotSelected;

       

        private bool CanSavePreset(object parameter) => IsPresetSelected &&
            (SelectedPreset.PresetType == PresetType.FrequencyIntensity ? SelectedPreset.TimeSlots.Any() : SelectedPreset.AccelerationTimeSlots.Any());

        private void SavePreset(object parameter)
        {
            try
            {
                // 构建presets文件夹路径
                //string presetsFolder = Path.Combine(Directory.GetCurrentDirectory(), "presets");
                string presetsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
                // 确保文件夹存在
                Directory.CreateDirectory(presetsFolder);

                // 构建完整文件路径
                var fileName = $"{SelectedPreset.Name}.json";
                var filePath = Path.Combine(presetsFolder, fileName);

                // 序列化并保存文件
                var json = JsonConvert.SerializeObject(SelectedPreset, Formatting.Indented);
                File.WriteAllText(filePath, json);
                MessageBox.Show($"预设 '{SelectedPreset.Name}' 已保存到 presets 文件夹！");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败: {ex.Message}");
            }
        }

        private void LoadPreset(object parameter)
        {
            try
            {
                // 构建presets文件夹路径
                string presetsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presets");
                // 确保文件夹存在
                Directory.CreateDirectory(presetsFolder);

                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "JSON文件 (*.json)|*.json|所有文件 (*.*)|*.*",
                    Title = "选择预设文件",
                    // 设置初始目录为presets文件夹
                    InitialDirectory = presetsFolder,
                    RestoreDirectory = true // 【新增】防止对话框修改程序的当前目录
                };

                if (dialog.ShowDialog() == true)
                {
                    var json = File.ReadAllText(dialog.FileName);
                    var preset = JsonConvert.DeserializeObject<DevicePreset>(json);

                    if (preset != null)
                    {
                        Presets.Add(preset);
                        SelectedPreset = preset;
                        MessageBox.Show($"预设 '{preset.Name}' 加载成功！");
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载失败: {ex.Message}");
            }
        }

        private bool CanApplyPreset(object parameter) => IsPresetSelected &&
            (SelectedPreset.PresetType == PresetType.FrequencyIntensity ? SelectedPreset.TimeSlots.Any() : SelectedPreset.AccelerationTimeSlots.Any());

        private void ApplyPreset(object parameter)
        {
            var typeName = SelectedPreset.PresetType == PresetType.FrequencyIntensity ? "频率强度型" : "加速度型";
            var count = SelectedPreset.PresetType == PresetType.FrequencyIntensity
                ? SelectedPreset.TimeSlots.Count
                : SelectedPreset.AccelerationTimeSlots.Count;

            MessageBox.Show($"预设 '{SelectedPreset.Name}' ({typeName}) 已应用！\n" +
                           $"包含 {count} 个时间段");
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // 1. 获得键盘焦点时全选（用于加速度类型的DataGrid）
        private void TextBox_GotKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        // 2. 鼠标左键按下时的预处理（用于加速度类型的DataGrid）
        private void TextBox_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // 只有当TextBox当前没有焦点时才处理
            if (sender is System.Windows.Controls.TextBox textBox && !textBox.IsKeyboardFocusWithin)
            {
                e.Handled = true; // 阻止默认的"点击放置光标"行为
                textBox.Focus();  // 手动触发聚焦，这将进而触发上面的 GotKeyboardFocus
            }
        }
    }
}
