using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// PopupKeyboardWindow.xaml 的交互逻辑
    /// 弹出式虚拟键盘窗口
    /// </summary>
    public partial class PopupKeyboardWindow : Window
    {
        private string _initialValue;
        private string _currentValue;
        private bool _allowDecimal;
        private bool _allowNegative;
        private KeyboardMode _mode;

        /// <summary>
        /// 键盘模式
        /// </summary>
        public enum KeyboardMode
        {
            Numeric,      // 纯数字
            Decimal,      // 数字+小数点
            SignedNumeric // 数字+小数点+负号
        }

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
        /// 创建弹出式键盘窗口
        /// </summary>
        /// <param name="initialValue">初始值</param>
        /// <param name="mode">键盘模式</param>
        /// <param name="backgroundColor">背景颜色</param>
        public PopupKeyboardWindow(string initialValue = "", KeyboardMode mode = KeyboardMode.Decimal, Brush backgroundColor = null)
        {
            InitializeComponent();
            
            _initialValue = initialValue ?? "";
            _currentValue = _initialValue;
            _mode = mode;
            _allowDecimal = mode == KeyboardMode.Decimal || mode == KeyboardMode.SignedNumeric;
            _allowNegative = mode == KeyboardMode.SignedNumeric;
            BackgroundColor = backgroundColor ?? Brushes.Gray;

            // 根据模式配置按钮可见性
            DecimalButton.Visibility = _allowDecimal ? Visibility.Visible : Visibility.Collapsed;
            NegativeButton.Visibility = _allowNegative ? Visibility.Visible : Visibility.Collapsed;

            DataContext = this;
            InputTextBox.Text = _currentValue;
            IsConfirmed = false;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 全选输入框内容，用户输入任意数字即可覆盖当前值
            InputTextBox.Focus();
            InputTextBox.SelectAll();
        }

        /// <summary>
        /// 数字按钮点击事件
        /// </summary>
        private void NumberButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button button)
            {
                string content = button.Content.ToString();
                
                // 处理小数点
                if (content == ".")
                {
                    if (!_allowDecimal)
                        return;
                    
                    if (_currentValue.Contains("."))
                        return; // 已经有小数点了
                }
                
                // 处理负号
                if (content == "-")
                {
                    if (!_allowNegative)
                        return;
                    
                    if (_currentValue.Contains("-"))
                    {
                        // 如果已有负号，移除它
                        _currentValue = _currentValue.Replace("-", "");
                    }
                    else
                    {
                        // 添加负号到开头
                        _currentValue = "-" + _currentValue;
                    }
                    
                    InputTextBox.Text = _currentValue;
                    return;
                }
                
                // 添加数字
                _currentValue += content;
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
        /// 清空按钮点击事件
        /// </summary>
        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            _currentValue = "";
            InputTextBox.Text = _currentValue;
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
            ResultValue = _initialValue; // 恢复初始值
            IsConfirmed = false;
            this.Close();
        }

        /// <summary>
        /// 在指定位置显示键盘（只设置位置，不显示窗口）
        /// </summary>
        /// <param name="targetElement">目标元素（可为空，为空时居中显示）</param>
        public void PositionNearElement(FrameworkElement targetElement)
        {
            if (targetElement == null)
            {
                // 居中显示
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                return;
            }

            try
            {
                // 获取目标元素在屏幕上的位置
                Point targetPosition = targetElement.PointToScreen(new Point(0, 0));
                
                // 获取屏幕工作区域
                var workArea = SystemParameters.WorkArea;
                
                // 计算窗口位置（在目标元素下方）
                double left = targetPosition.X;
                double top = targetPosition.Y + targetElement.ActualHeight + 5;
                
                // 确保窗口不会超出屏幕边界
                this.UpdateLayout();
                this.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                
                double windowWidth = this.DesiredSize.Width;
                double windowHeight = this.DesiredSize.Height;
                
                // 水平方向调整
                if (left + windowWidth > workArea.Right)
                {
                    left = workArea.Right - windowWidth - 10;
                }
                if (left < workArea.Left)
                {
                    left = workArea.Left + 10;
                }
                
                // 垂直方向调整（如果下方空间不足，显示在上方）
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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"定位键盘窗口错误: {ex.Message}");
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        /// <summary>
        /// 静态方法：显示数字键盘并返回结果
        /// </summary>
        /// <param name="targetElement">目标元素（可为空）</param>
        /// <param name="initialValue">初始值</param>
        /// <param name="mode">键盘模式</param>
        /// <param name="backgroundColor">背景颜色</param>
        /// <returns>用户输入的值，如果取消则返回null</returns>
        public static string ShowNumericKeyboard(FrameworkElement targetElement, string initialValue = "", 
                                                   KeyboardMode mode = KeyboardMode.Decimal, 
                                                   Brush backgroundColor = null)
        {
            var keyboard = new PopupKeyboardWindow(initialValue, mode, backgroundColor);
            
            // 设置所有者窗口（如果targetElement不为空）
            if (targetElement != null)
            {
                keyboard.Owner = Window.GetWindow(targetElement);
            }
            
            // 先定位窗口位置
            keyboard.PositionNearElement(targetElement);
            
            // 使用 ShowDialog 显示模态窗口
            keyboard.ShowDialog();
            
            if (keyboard.IsConfirmed)
            {
                return keyboard.ResultValue;
            }
            else
            {
                return null; // 用户取消了输入
            }
        }
    }
}
