using RAM100_PRISM_2.ViewModels;
using System;
using System.Diagnostics;
using System.Timers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RAM100_PRISM_2.Views
{
    /// <summary>
    /// AutoControl.xaml 的交互逻辑
    /// </summary>
    public partial class AutoControl : UserControl
    {
        

        public AutoControl()
        {
            InitializeComponent();
            
            Debug.WriteLine($"AutoControl 已初始化");
        }
        // 1. 获得键盘焦点时全选
        private void TextBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                textBox.SelectAll();
            }
        }

        // 2. 鼠标左键按下时的预处理
        private void TextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 只有当TextBox当前没有焦点时才处理
            if (sender is TextBox textBox && !textBox.IsKeyboardFocusWithin)
            {
                e.Handled = true; // 阻止默认的"点击放置光标"行为
                textBox.Focus();  // 手动触发聚焦，这将进而触发上面的 GotKeyboardFocus
            }
        }










    }
}