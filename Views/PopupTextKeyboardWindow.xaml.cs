using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// PopupTextKeyboardWindow.xaml 的交互逻辑
    /// 弹出式字母键盘窗口
    /// </summary>
    public partial class PopupTextKeyboardWindow : Window
    {
        private string _initialValue;
        private string _currentValue;
        private bool _isUpperCase = true;

        /// <summary>
        /// 用户输入的最终值
        /// </summary>
        public string ResultValue { get; private set; }

        /// <summary>
        /// 是否用户确认了输入
        /// </summary>
        public bool IsConfirmed { get; private set; }

        /// <summary>
        /// 键盘背景颜色
        /// </summary>
        public Brush BackgroundColor { get; set; }

        /// <summary>
        /// 创建弹出式字母键盘窗口
        /// </summary>
        public PopupTextKeyboardWindow(string initialValue = "", Brush backgroundColor = null)
        {
            InitializeComponent();
            
            _initialValue = initialValue ?? "";
            _currentValue = _initialValue;
            BackgroundColor = backgroundColor ?? Brushes.Gray;

            DataContext = this;
            InputTextBox.Text = _currentValue;
            IsConfirmed = false;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 全选输入框内容，用户输入任意字符即可覆盖当前值
            InputTextBox.Focus();
            InputTextBox.SelectAll();
        }

        /// <summary>
        /// 字母按钮点击事件
        /// </summary>
        private void LetterButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                string letter = button.Content.ToString();
                
                // 根据大小写状态添加字母
                if (!_isUpperCase)
                {
                    letter = letter.ToLower();
                }
                
                _currentValue += letter;
                InputTextBox.Text = _currentValue;
            }
        }

        /// <summary>
        /// 退格按钮点击事件
        /// </summary>
        private void BackspaceButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_currentValue))
            {
                _currentValue = _currentValue.Substring(0, _currentValue.Length - 1);
                InputTextBox.Text = _currentValue;
            }
        }

        /// <summary>
        /// 空格按钮点击事件
        /// </summary>
        private void SpaceButton_Click(object sender, RoutedEventArgs e)
        {
            _currentValue += " ";
            InputTextBox.Text = _currentValue;
        }

        /// <summary>
        /// 清空按钮点击事件
        /// </summary>
        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            _currentValue = "";
            InputTextBox.Text = _currentValue;
        }

        /// <summary>
        /// 大小写切换按钮点击事件
        /// </summary>
        private void ShiftButton_Click(object sender, RoutedEventArgs e)
        {
            _isUpperCase = !_isUpperCase;
            
            // 更新所有字母按钮的显示
            var letterButtons = FindVisualChildren<Button>(this).Where(b => 
            {
                string content = b.Content?.ToString();
                return content != null && content.Length == 1 && char.IsLetter(content[0]);
            });

            foreach (var button in letterButtons)
            {
                string letter = button.Content.ToString();
                button.Content = _isUpperCase ? letter.ToUpper() : letter.ToLower();
            }
        }

        /// <summary>
        /// 确认按钮点击事件
        /// </summary>
        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            ResultValue = _currentValue;
            IsConfirmed = true;
            this.Close();
        }

        /// <summary>
        /// 取消按钮点击事件
        /// </summary>
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            ResultValue = _initialValue;
            IsConfirmed = false;
            this.Close();
        }

        /// <summary>
        /// 在指定位置显示键盘（只设置位置，不显示窗口）
        /// </summary>
        public void PositionNearElement(FrameworkElement targetElement)
        {
            if (targetElement == null)
            {
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                return;
            }

            try
            {
                Point targetPosition = targetElement.PointToScreen(new Point(0, 0));
                var workArea = SystemParameters.WorkArea;
                
                double left = targetPosition.X;
                double top = targetPosition.Y + targetElement.ActualHeight + 5;
                
                this.UpdateLayout();
                this.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                
                double windowWidth = this.DesiredSize.Width;
                double windowHeight = this.DesiredSize.Height;
                
                if (left + windowWidth > workArea.Right)
                {
                    left = workArea.Right - windowWidth - 10;
                }
                if (left < workArea.Left)
                {
                    left = workArea.Left + 10;
                }
                if (top + windowHeight > workArea.Bottom)
                {
                    top = targetPosition.Y - windowHeight - 5;
                }
                if (top < workArea.Top)
                {
                    top = workArea.Top + 10;
                }
                
                this.Left = left;
                this.Top = top;
                this.WindowStartupLocation = WindowStartupLocation.Manual;
            }
            catch
            {
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        /// <summary>
        /// 静态方法：显示字母键盘并返回结果
        /// </summary>
        public static string ShowTextKeyboard(FrameworkElement targetElement, string initialValue = "", 
                                               Brush backgroundColor = null)
        {
            var keyboard = new PopupTextKeyboardWindow(initialValue, backgroundColor);
            
            if (targetElement != null)
            {
                keyboard.Owner = Window.GetWindow(targetElement);
            }
            
            keyboard.PositionNearElement(targetElement);
            keyboard.ShowDialog();
            
            if (keyboard.IsConfirmed)
            {
                return keyboard.ResultValue;
            }
            else
            {
                return null;
            }
        }

        /// <summary>
        /// 查找所有子元素
        /// </summary>
        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject depObj) where T : DependencyObject
        {
            if (depObj != null)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(depObj); i++)
                {
                    DependencyObject child = VisualTreeHelper.GetChild(depObj, i);
                    if (child != null && child is T)
                    {
                        yield return (T)child;
                    }

                    foreach (T childOfChild in FindVisualChildren<T>(child))
                    {
                        yield return childOfChild;
                    }
                }
            }
        }
    }
}
