using ImTools;
using RAM100_PRISM_2.Services;
using RAM100_PRISM_2.ViewModels;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace RAM100_PRISM_2.Views
{
    public partial class acceDataView : UserControl, IDisposable
    {
        private accDataViewModel _viewModel;
        private DispatcherTimer _uiTimer;

        //private ScottPlot.Plottable.ScatterPlot _scatter;
        // 使用数组存储 4 条曲线对象
        private ScottPlot.Plottable.ScatterPlot[] _scatters = new ScottPlot.Plottable.ScatterPlot[4];

        // 预分配数组，避免 30FPS 的循环中不断 new 数组
        private double[] _renderXs = new double[1000];

        //private double[] _renderYs = new double[1000];
        private double[][] _renderYs = new double[4][];
        private bool _isDisposed = false;

        // 记录上次用于绘图的数据的 CaptureIndex，只有当新的 display packet 到来时才更新绘图
        private long _lastDisplayCaptureIndex = -1;

        public acceDataView()
        {
            InitializeComponent();
            // 初始化数据数组，避免空引用
            for (int i = 0; i < 4; i++)
            {
                _renderYs[i] = new double[1000];
            }
            InitChart();

            // 初始化定时器：25ms (约40帧)，仅用于同步 ViewModel 状态，不直接更新图表
            _uiTimer = new DispatcherTimer(DispatcherPriority.Render);
            _uiTimer.Interval = TimeSpan.FromMilliseconds(25);
            _uiTimer.Tick += OnUiTimerTick;

            this.Loaded += (s, e) =>
            {
                _viewModel = this.DataContext as accDataViewModel;

                if (_viewModel != null)
                {
                    // 订阅 ViewModel 的 DisplayPacketReceived 事件，确保图表按照数据包到达速率更新
                    _viewModel.DisplayPacketReceived += OnDisplayPacketReceived;
                }

                _uiTimer.Start();
            };

            this.Unloaded += (s, e) =>
            {
                _uiTimer.Stop();
                if (_viewModel != null)
                {
                    _viewModel.DisplayPacketReceived -= OnDisplayPacketReceived;
                }
            };
        }

        private void InitChart()
        {
            // 1. 基础样式设置
            wpfPlot.Plot.Style(ScottPlot.Style.Default);
            //wpfPlot.Plot.Title("四通道实时加速度数据");
            wpfPlot.Plot.XAxis.DateTimeFormat(true);
            wpfPlot.Plot.XAxis.TickLabelFormat("HH:mm:ss", dateTimeFormat: true);
            wpfPlot.Plot.YLabel("Acceleration (g)");
            wpfPlot.Plot.SetAxisLimitsY(0, 120);
            // 字体
            // 设置字体为新罗马 (Times New Roman)
          
            wpfPlot.Plot.XAxis.TickLabelStyle(fontName: "Times New Roman", fontSize: 14);
            wpfPlot.Plot.YAxis.TickLabelStyle(fontName: "Times New Roman", fontSize: 14);

            // 设置图表背景色，与外层 Grid 一致 (#F5F5F5)
            var bgColor = System.Drawing.Color.FromArgb(245, 245, 245); // #F5F5F5
            wpfPlot.Plot.Style(figureBackground: bgColor, dataBackground: bgColor);
   

            // 2. 【核心】定义通道1颜色
            var colors = new System.Drawing.Color[] {
                Color.Blue,          // 通道 1
                Color.Green,         // 通道 2
                Color.Orange,        // 通道 3
                Color.Red            // 通道 4 (温度)
            };

            // 只初始化第1条曲线（通道1）
            _scatters[0] = wpfPlot.Plot.AddScatter(_renderXs, _renderYs[0]);
            _scatters[0].Color = colors[0];
            _scatters[0].LineWidth = 2.0;
            _scatters[0].MarkerSize = 0;
            _scatters[0].Label = $"通道 1";

            // 不创建其余曲线，保证只显示通道1
            for (int i = 1; i < 4; i++)
            {
                _scatters[i] = null;
            }

            // 刷新显示
            wpfPlot.Refresh();
        }

        // 这个处理器在数据包（display packet）到达时被调用，以加速度的更新速率驱动图表刷新
        private void OnDisplayPacketReceived(object sender, AccelerationData data)
        {
            if (_isDisposed || _viewModel == null) return;

            // 确保在 UI 线程执行
            Dispatcher.Invoke(() =>
            {
                // 简单保护：如果 ChartBuffer 为空则不更新
                int count = 0;
                lock (_viewModel.ChartBuffer)
                {
                    count = _viewModel.ChartBuffer.Count;
                    if (count == 0) return;

                    // 如果缓冲区最后一条就是我们已经绘制过的，也跳过
                    var latestCaptureIndex = _viewModel.ChartBuffer[count - 1].CaptureIndex;
                    if (latestCaptureIndex == _lastDisplayCaptureIndex) return;

                    // 自动扩容
                    if (count > _renderXs.Length)
                    {
                        int newSize = count + 500;
                        Array.Resize(ref _renderXs, newSize);
                        for (int c = 0; c < 4; c++) Array.Resize(ref _renderYs[c], newSize);
                    }

                    for (int i = 0; i < count; i++)
                    {
                        var dataItem = _viewModel.ChartBuffer[i];
                        _renderXs[i] = dataItem.Timestamp.ToOADate();
                        // 仅填充通道1数据，其他通道保留但不绘制
                        _renderYs[0][i] = dataItem.Ch1Value;
                    }

                    _lastDisplayCaptureIndex = _viewModel.ChartBuffer[count - 1].CaptureIndex;
                }

                var currentXs = _renderXs.Take(count).ToArray();

                // 只更新第1条曲线
                if (_scatters[0] != null && _scatters[0].IsVisible)
                {
                    var currentYsChannel = _renderYs[0].Take(count).ToArray();
                    _scatters[0].Update(currentXs, currentYsChannel);
                }

                if (count > 0)
                {
                    double lastTime = _renderXs[count - 1];
                    double windowLeft = lastTime - TimeSpan.FromSeconds(10).TotalDays;
                    double windowRight = lastTime + TimeSpan.FromSeconds(1).TotalDays;
                    wpfPlot.Plot.SetAxisLimitsX(windowLeft, windowRight);

                    if (_viewModel.ResultValue > 120)
                        wpfPlot.Plot.AxisAutoY();
                    else
                        wpfPlot.Plot.SetAxisLimitsY(0, 120);
                }

                wpfPlot.Render();
            });
        }

        private void OnUiTimerTick(object sender, EventArgs e)
        {
            if (_viewModel == null || _isDisposed) return;

            // 仅用于同步 ViewModel 的文字/状态，不直接触发图表更新（图表由 OnDisplayPacketReceived 驱动）
            _viewModel.RefreshUI();
        }

        public void Dispose()
        {
            if (!_isDisposed)
            {
                _uiTimer?.Stop();
                if (_viewModel != null) _viewModel.DisplayPacketReceived -= OnDisplayPacketReceived;
                _isDisposed = true;
            }
        }

        // 只允许输入数字
        private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !Regex.IsMatch(e.Text, @"^[0-9]+$");
        }
    }
}