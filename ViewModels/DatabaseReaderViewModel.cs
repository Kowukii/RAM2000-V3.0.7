using Microsoft.Win32;
using Prism.Commands;
using Prism.Mvvm;
using RAM100_PRISM_2.Models;
using RAM100_PRISM_2.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;


namespace RAM100_PRISM_2.ViewModels
{
    public class DatabaseReaderViewModel : BindableBase
    {
        #region 属性

        private ObservableCollection<SequenceModel> _sequences;
        public ObservableCollection<SequenceModel> Sequences
        {
            get => _sequences;
            set => SetProperty(ref _sequences, value);
        }

        private SequenceModel _selectedSequence;
        public SequenceModel SelectedSequence
        {
            get => _selectedSequence;
            set
            {
                if (SetProperty(ref _selectedSequence, value))
                {
                    _ = LoadDataFromSequenceAsync();
                }
            }
        }

        private ObservableCollection<AccelerationData> _accelerationData;
        public ObservableCollection<AccelerationData> AccelerationData
        {
            get => _accelerationData;
            set => SetProperty(ref _accelerationData, value);
        }

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading;
            set { SetProperty(ref _isLoading, value); OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsNotLoading))); }
        }
        public bool IsNotLoading => !IsLoading;

        private string _statusMessage = "就绪";
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private bool _isSidebarExpanded = true;
        public bool IsSidebarExpanded
        {
            get => _isSidebarExpanded;
            set { SetProperty(ref _isSidebarExpanded, value); OnPropertyChanged(new PropertyChangedEventArgs(nameof(SidebarWidth))); }
        }
        public GridLength SidebarWidth => IsSidebarExpanded ? new GridLength(300) : new GridLength(0);

        #endregion

        #region ScottPlot 数据源
        public double[] RenderXs { get; private set; }
        public double[] RenderYs1 { get; private set; }
        public double[] RenderYs2 { get; private set; }
        public double[] RenderYs3 { get; private set; }
        public double[] RenderYs4 { get; private set; }
        public event EventHandler ChartDataUpdated;

        private double _silenceThreshold = 0.05;
        public double SilenceThreshold
        {
            get => _silenceThreshold;
            set { SetProperty(ref _silenceThreshold, value); UpdateChartIfDataExists(); }
        }

        private int _keepContextPoints = 5;
        public int KeepContextPoints
        {
            get => _keepContextPoints;
            set { SetProperty(ref _keepContextPoints, value); UpdateChartIfDataExists(); }
        }
        #endregion

        #region 分页属性
        private int _currentPage = 1;
        public int CurrentPage
        {
            get => _currentPage;
            set
            {
                if (SetProperty(ref _currentPage, value) && SelectedSequence != null)
                    _ = LoadCurrentPageAsync();
            }
        }

        private int _pageSize = 1000;
        public int PageSize
        {
            get => _pageSize;
            set
            {
                if (SetProperty(ref _pageSize, value))
                {
                    CurrentPage = 1;
                    if (SelectedSequence != null)
                        _ = LoadDataFromSequenceAsync();
                }
            }
        }

        private int _totalRecords;
        public int TotalRecords
        {
            get => _totalRecords;
            set => SetProperty(ref _totalRecords, value);
        }

        public int TotalPages => (int)Math.Ceiling((double)TotalRecords / PageSize);

        public bool CanPrevPage => CurrentPage > 1;
        public bool CanNextPage => CurrentPage < TotalPages;
        #endregion

        #region 命令
        public DelegateCommand RefreshCommand { get; }
        public DelegateCommand ExportToCsvCommand { get; }
        public DelegateCommand ToggleSidebarCommand { get; }
        public DelegateCommand PrevPageCommand { get; }
        public DelegateCommand NextPageCommand { get; }

        #endregion

        private readonly ILogService _logger;
        private readonly IAccelerationRepository _repository;

        // 图表最大显示点数（统一采样阈值，避免二次采样）
        private const int MAX_CHART_POINTS = 50000;

        public DatabaseReaderViewModel(ILogService logger, IAccelerationRepository repository)
        {
            _logger = logger;
            _repository = repository;
            _logger.Info("初始化 DatabaseReaderViewModel");

            Sequences = new ObservableCollection<SequenceModel>();
            AccelerationData = new ObservableCollection<AccelerationData>();

            RefreshCommand = new DelegateCommand(async () => await LoadSequencesAsync());
            ExportToCsvCommand = new DelegateCommand(ExportToCsv);
            ToggleSidebarCommand = new DelegateCommand(() => IsSidebarExpanded = !IsSidebarExpanded);
            PrevPageCommand = new DelegateCommand(() =>
            {
                if (CurrentPage > 1) CurrentPage--;
                PrevPageCommand?.RaiseCanExecuteChanged();
                NextPageCommand?.RaiseCanExecuteChanged();
            }, () => CurrentPage > 1);
            NextPageCommand = new DelegateCommand(() =>
            {
                if (CurrentPage < TotalPages) CurrentPage++;
                PrevPageCommand?.RaiseCanExecuteChanged();
                NextPageCommand?.RaiseCanExecuteChanged();
            }, () => CurrentPage < TotalPages);

            _ = LoadSequencesAsync();
        }

        private void UpdateChartIfDataExists()
        {
            if (AccelerationData?.Count > 0)
                UpdateChartData(AccelerationData.ToList());
        }

        #region 数据交互逻辑

        // 1. 加载序列列表（通过 Repository）
        public async Task LoadSequencesAsync()
        {
            if (!_repository.DatabaseExists) { StatusMessage = "数据库文件不存在"; _logger.Warn($"数据库文件不存在: {_repository.DatabasePath}"); return; }

            IsLoading = true;

            try
            {
                var list = await _repository.GetSequencesAsync();

                Application.Current.Dispatcher.Invoke(() => {
                    Sequences.Clear();
                    foreach (var s in list) Sequences.Add(s);
                    StatusMessage = $"查找到 {list.Count} 个实验序列";
                });
            }
            catch (Exception ex) { StatusMessage = $"查询失败: {ex.Message}"; _logger.Error("加载序列列表异常", ex); }
            finally { IsLoading = false; }
        }

        // 2. 根据 SequenceId 加载详细数据（首次加载）
        public async Task LoadDataFromSequenceAsync()
        {
            if (SelectedSequence == null) return;
            CurrentPage = 1;
            await LoadCurrentPageAsync();
            // 首次加载时同时加载图表
            await LoadChartOnlyAsync();
        }

        // 加载当前页数据（通过 Repository）
        private async Task LoadCurrentPageAsync()
        {
            if (SelectedSequence == null) return;
            IsLoading = true;
            var currentSeqId = SelectedSequence.Id;
            var page = CurrentPage;

            try
            {
                var result = await _repository.GetPagedDataAsync(currentSeqId, page, PageSize);

                Application.Current.Dispatcher.Invoke(() =>
                {
                    TotalRecords = result.total;
                    RaisePropertyChanged(nameof(TotalPages));
                    RaisePropertyChanged(nameof(CanPrevPage));
                    RaisePropertyChanged(nameof(CanNextPage));
                    PrevPageCommand?.RaiseCanExecuteChanged();
                    NextPageCommand?.RaiseCanExecuteChanged();
                    StatusMessage = $"序列 {currentSeqId}: 第 {page}/{TotalPages} 页 (共 {result.total} 条)";

                    AccelerationData = new ObservableCollection<AccelerationData>(result.data);
                });
            }
            catch (Exception ex) { StatusMessage = $"加载详情失败: {ex.Message}"; }
            finally { IsLoading = false; }
        }

        /// <summary>
        /// 仅加载图表数据（通过 Repository 采样，在 ViewModel 层做阈值过滤）
        /// </summary>
        private async Task LoadChartOnlyAsync()
        {
            if (SelectedSequence == null) return;
            var currentSeqId = SelectedSequence.Id;
            const int maxPoints = MAX_CHART_POINTS;

            try
            {
                var chartData = await Task.Run(async () =>
                {
                    long totalCount = await _repository.GetDataCountAsync(currentSeqId);
                    int skipFactor = totalCount > maxPoints ? (int)(totalCount / maxPoints) : 1;

                    var rawData = await _repository.GetSampledDataAsync(currentSeqId, skipFactor);

                    // 在 ViewModel 层做阈值过滤和断点插入
                    var xs = new List<double>(Math.Min(maxPoints, (int)totalCount));
                    var ys1 = new List<double>(Math.Min(maxPoints, (int)totalCount));
                    var ys2 = new List<double>(Math.Min(maxPoints, (int)totalCount));
                    var ys3 = new List<double>(Math.Min(maxPoints, (int)totalCount));
                    var ys4 = new List<double>(Math.Min(maxPoints, (int)totalCount));

                    double threshold = Math.Abs(SilenceThreshold);
                    bool lastWasKept = false;

                    foreach (var d in rawData)
                    {
                        double tsOADate = d.Timestamp.ToOADate();
                        double maxVal = Math.Max(Math.Max(Math.Abs(d.Ch1Value), Math.Abs(d.Ch2Value)),
                                                 Math.Max(Math.Abs(d.Ch3Value), Math.Abs(d.Ch4Value)));
                        bool keep = maxVal > threshold;

                        if (keep)
                        {
                            if (xs.Count > 0 && !lastWasKept)
                            {
                                xs.Add(tsOADate - 1e-6);
                                ys1.Add(double.NaN);
                                ys2.Add(double.NaN);
                                ys3.Add(double.NaN);
                                ys4.Add(double.NaN);
                            }

                            xs.Add(tsOADate);
                            ys1.Add(d.Ch1Value);
                            ys2.Add(d.Ch2Value);
                            ys3.Add(d.Ch3Value);
                            ys4.Add(d.Ch4Value);
                            lastWasKept = true;
                        }
                        else
                        {
                            lastWasKept = false;
                        }
                    }

                    return (xs: xs.ToArray(), ys1: ys1.ToArray(), ys2: ys2.ToArray(), ys3: ys3.ToArray(), ys4: ys4.ToArray(), totalCount: totalCount);
                });

                Application.Current.Dispatcher.Invoke(() =>
                {
                    RenderXs = chartData.xs;
                    RenderYs1 = chartData.ys1;
                    RenderYs2 = chartData.ys2;
                    RenderYs3 = chartData.ys3;
                    RenderYs4 = chartData.ys4;

                    ChartDataUpdated?.Invoke(this, EventArgs.Empty);

                    double compressionRatio = chartData.xs.Length > 0
                        ? 100.0 * (1.0 - (double)chartData.xs.Length / chartData.totalCount)
                        : 0;
                    StatusMessage = $"记录数: {chartData.totalCount} | 显示点数: {chartData.xs.Length} | 压缩率: {compressionRatio:F1}%";
                });
            }
            catch (Exception ex)
            {
                _logger.Error("图表数据加载异常", ex);
            }
        }

        private void ExportToCsv()
        {
            if (AccelerationData.Count == 0) { StatusMessage = "没有数据可导出"; return; }

            try
            {
                var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"Export_{DateTime.Now:yyyyMMdd_HHmmss}.csv" };
                if (dlg.ShowDialog() == true)
                {
                    using (var sw = new StreamWriter(dlg.FileName, false, System.Text.Encoding.UTF8))
                    {
                        sw.WriteLine("Timestamp,Index,Freq,Intensity,Ch1,Ch2,Ch3,Ch4");
                        foreach (var d in AccelerationData)
                        {
                            sw.WriteLine($"{d.Timestamp:yyyy-MM-dd HH:mm:ss.fff},{d.CaptureIndex},{d.Frequency},{d.Intensity},{d.Ch1Value},{d.Ch2Value},{d.Ch3Value},{d.Ch4Value}");
                        }
                    }
                    StatusMessage = $"导出成功: {dlg.FileName}";
                }
            }
            catch (Exception ex) { StatusMessage = $"导出失败: {ex.Message}"; }
        }

        // 兼容旧代码：当用户调整 SilenceThreshold 时重新处理已加载的分页数据
        private void UpdateChartData(List<AccelerationData> rawData)
        {
            if (rawData == null || rawData.Count == 0) return;

            var xs = new List<double>();
            var ys1 = new List<double>();
            var ys2 = new List<double>();
            var ys3 = new List<double>();
            var ys4 = new List<double>();

            double threshold = Math.Abs(SilenceThreshold);
            bool lastWasKept = false;

            foreach (var d in rawData)
            {
                double maxVal = Math.Max(Math.Max(Math.Abs(d.Ch1Value), Math.Abs(d.Ch2Value)),
                                         Math.Max(Math.Abs(d.Ch3Value), Math.Abs(d.Ch4Value)));
                bool keep = maxVal > threshold;

                if (keep)
                {
                    if (xs.Count > 0 && !lastWasKept)
                    {
                        xs.Add(d.Timestamp.ToOADate() - 1e-6);
                        ys1.Add(double.NaN); ys2.Add(double.NaN);
                        ys3.Add(double.NaN); ys4.Add(double.NaN);
                    }
                    xs.Add(d.Timestamp.ToOADate());
                    ys1.Add(d.Ch1Value);
                    ys2.Add(d.Ch2Value);
                    ys3.Add(d.Ch3Value);
                    ys4.Add(d.Ch4Value);
                    lastWasKept = true;
                }
                else
                {
                    lastWasKept = false;
                }
            }

            RenderXs = xs.ToArray();
            RenderYs1 = ys1.ToArray();
            RenderYs2 = ys2.ToArray();
            RenderYs3 = ys3.ToArray();
            RenderYs4 = ys4.ToArray();

            Application.Current.Dispatcher.Invoke(() =>
            {
                ChartDataUpdated?.Invoke(this, EventArgs.Empty);
            });
        }

        #endregion
    }
}
