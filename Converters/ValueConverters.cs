using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace RAM100_PRISM_2.Converters
{
    // 1. 布尔值转颜色 (用于指示灯)
    public class BoolToColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isRunning && isRunning)
            {
                return new SolidColorBrush(Color.FromRgb(39, 174, 96)); // 绿色 (#27AE60)
            }
            return new SolidColorBrush(Color.FromRgb(189, 195, 199)); // 灰色 (#BDC3C7)
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    // 2. 布尔值转文字 (用于状态描述)
    public class StatusTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (value is bool isRunning && isRunning) ? "自动控制中" : "已停止";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    // 3. 索引转通道数 (用于 ComboBox: 0123 对应 1234)
    public class IndexToCountConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (int)value - 1; // 1234 -> 0123
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return (int)value + 1; // 0123 -> 1234
        }
    }
}