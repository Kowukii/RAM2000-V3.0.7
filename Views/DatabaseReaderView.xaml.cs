using RAM100_PRISM_2.ViewModels;
using System.Drawing;
using System.Windows.Controls;

namespace RAM100_PRISM_2.Views
{
    public partial class DatabaseReaderView : System.Windows.Controls.UserControl
    {
        private DatabaseReaderViewModel _viewModel;

        public DatabaseReaderView()
        {
            InitializeComponent();
            InitChartStyle();

            this.DataContextChanged += (s, e) =>
            {
                if (this.DataContext is DatabaseReaderViewModel vm)
                {
                    _viewModel = vm;
                    _viewModel.ChartDataUpdated -= OnChartDataUpdated;
                    _viewModel.ChartDataUpdated += OnChartDataUpdated;
                }
            };
        }

        private void InitChartStyle()
        {
            // 【修改点】 显式指定 White 样式，确保背景纯白，坐标轴黑色
            //HistoryPlot.Plot.Style(ScottPlot.Style.White);

            HistoryPlot.Plot.XAxis.DateTimeFormat(true);
            HistoryPlot.Plot.YLabel("加速度 (g)");
            HistoryPlot.Plot.XAxis.Label("时间");

            HistoryPlot.Plot.SetAxisLimitsY(0, 100);
            HistoryPlot.Plot.Legend(location: ScottPlot.Alignment.UpperRight);
            HistoryPlot.Refresh();
        }

        private void OnChartDataUpdated(object sender, System.EventArgs e)
        {
            if (_viewModel == null) return;

            HistoryPlot.Plot.Clear();

            if (_viewModel.RenderXs == null || _viewModel.RenderXs.Length == 0)
            {
                HistoryPlot.Refresh();
                return;
            }

            var p1 = HistoryPlot.Plot.AddScatter(_viewModel.RenderXs, _viewModel.RenderYs1, Color.Red);
            p1.Label = "CH1"; p1.MarkerSize = 0; p1.LineWidth = 1.2;

            var p2 = HistoryPlot.Plot.AddScatter(_viewModel.RenderXs, _viewModel.RenderYs2, Color.Green);
            p2.Label = "CH2"; p2.MarkerSize = 0; p2.LineWidth = 1.2;

            var p3 = HistoryPlot.Plot.AddScatter(_viewModel.RenderXs, _viewModel.RenderYs3, Color.Blue);
            p3.Label = "CH3"; p3.MarkerSize = 0; p3.LineWidth = 1.2;

            var p4 = HistoryPlot.Plot.AddScatter(_viewModel.RenderXs, _viewModel.RenderYs4, Color.Orange);
            p4.Label = "CH4"; p4.MarkerSize = 0; p4.LineWidth = 1.2;

            HistoryPlot.Plot.AxisAutoX();
            HistoryPlot.Plot.SetAxisLimitsY(0, 100);

            HistoryPlot.Refresh();
        }
    }
}