using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ScottPlot;
using System.Windows.Threading;
using RAM100_PRISM_2.ViewModels;

namespace RAM100_PRISM_2.Views
{
    public partial class NiDirectView : UserControl
    {
        private ScottPlot.Plottable.SignalPlot _signal; // 4.1 中的类型名
        private DispatcherTimer _plotTimer;

        public NiDirectView()
        {
            InitializeComponent();

            // 4.1 的配置风格
            NiPlot.Plot.Title("NI-9230 加速度实时波形 (ScottPlot 4.1)");
            NiPlot.Plot.XLabel("采样点");
            NiPlot.Plot.YLabel("加速度 (G)");
            NiPlot.Plot.SetAxisLimits(yMin: -1, yMax: 1); // 4.1 的限位方法

            this.DataContextChanged += (s, e) =>
            {
                if (DataContext is NiDirectViewModel vm)
                {
                    NiPlot.Plot.Clear();
                    // 4.1 中添加信号的方法
                    _signal = NiPlot.Plot.AddSignal(vm.DisplayBuffer);
                    _signal.Color = System.Drawing.Color.Blue; // 4.1 使用 System.Drawing.Color
                    NiPlot.Render(); // 4.1 使用 Render 而不是 Refresh
                }
            };

            _plotTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            _plotTimer.Tick += (s, e) =>
            {
                if (DataContext is NiDirectViewModel vm)
                {
                    vm.RefreshUI();
                    // 4.1 核心刷新命令
                    NiPlot.Render();
                }
            };
            _plotTimer.Start();
        }
    }
}