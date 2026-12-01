using GeoChemistryNexus.Controls;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using GeoChemistryNexus.ViewModels.Geochemistry;
using ScottPlot;
using ScottPlot.WPF;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>
    /// 闭合效应校正向导的界面。状态与计算都在 <see cref="ClosureWorkbenchViewModel"/>，
    /// 这里负责输入表 / 结果表、各步骤的图表和序贯二分矩阵编辑器。
    /// </summary>
    public partial class ClosureWorkbenchView : UserControl
    {
        private readonly ClosureWorkbenchViewModel _vm;
        private readonly ClosureSheetController _major;
        private readonly ClosureSheetController _trace;
        private bool _refreshQueued;
        private bool _syncingAxes;
        private LogRatioResult? _shownResult;
        private string[] _alrNames = [];

        public ClosureWorkbenchView(ClosureWorkbenchViewModel viewModel)
        {
            _vm = viewModel;
            DataContext = viewModel;
            _vm.MajorDataActions = new ReoGridDataActions(() => MajorGrid, clearOverride: ClearMajorSheet);
            _vm.TraceDataActions = new ReoGridDataActions(() => TraceGrid, clearOverride: ClearTraceSheet);
            InitializeComponent();

            _major = new ClosureSheetController(MajorGrid, CompositionKind.Major, _vm.NextVersion, r => _vm.ApplySheetRead(CompositionKind.Major, r));
            _trace = new ClosureSheetController(TraceGrid, CompositionKind.Trace, _vm.NextVersion, r => _vm.ApplySheetRead(CompositionKind.Trace, r));
            ClosureResultSheet.Initialize(ResultGrid);

            // “选择元素”的勾选结果决定输入表显示哪些列；表格重读后参与计算的列随之更新。
            _major.SetVisibleParts(_vm.SelectedParts(CompositionKind.Major), read: false);
            _trace.SetVisibleParts(_vm.SelectedParts(CompositionKind.Trace), read: false);
            _vm.PartsChanged += OnPartsChanged;

            // 结果页的四张图禁用鼠标交互（无拖动、无缩放），其余步骤的图同样保持静态。
            foreach (var plot in new[] { ZeroPlot, SumsPlot, DenPlot, PartTreePlot, ResPlotA, ResPlotBox, CorrPlotRaw, CorrPlotAfter })
                plot.UserInputProcessor.Disable();

            DenPlot.MouseLeftButtonUp += OnDenominatorPlotClick;
            DenPlot.MouseMove += OnDenominatorPlotMove;

            _vm.Changed += (_, _) => QueueRefresh();
            // 结果图表和工作表在 Background 优先级刷新，遮罩等它们就绪后再淡出。
            _vm.WaitForResultViewAsync = async () => await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            _vm.TableReplaced += OnTableReplaced;
            _vm.PrimaryChartSaver = path =>
            {
                try
                {
                    ResPlotA.Plot.SavePng(path, 1100, 800);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };
            
            // 设置各种图表的导出器
            _vm.ChartSavers["chart_svg"] = path =>
            {
                try
                {
                    ResPlotA.Plot.SaveSvg(path, 1100, 800);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };
            
            _vm.ChartSavers["corr_chart"] = path =>
            {
                try
                {
                    // 导出相关矩阵图：从两张图中选择非隐藏的那张
                    if (CorrPlotRaw.IsVisible) CorrPlotRaw.Plot.SavePng(path, 550, 500);
                    else if (CorrPlotAfter.IsVisible) CorrPlotAfter.Plot.SavePng(path, 550, 500);
                    else CorrPlotRaw.Plot.SavePng(path, 550, 500); // 默认
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };
            
            _vm.ChartSavers["corr_chart_svg"] = path =>
            {
                try
                {
                    if (CorrPlotRaw.IsVisible) CorrPlotRaw.Plot.SaveSvg(path, 550, 500);
                    else if (CorrPlotAfter.IsVisible) CorrPlotAfter.Plot.SaveSvg(path, 550, 500);
                    else CorrPlotRaw.Plot.SaveSvg(path, 550, 500);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };
            
            _vm.ChartSavers["boxes_chart"] = path =>
            {
                try
                {
                    if (ResPlotBox.IsVisible) ResPlotBox.Plot.SavePng(path, 1100, 400);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };
            
            _vm.ChartSavers["boxes_chart_svg"] = path =>
            {
                try
                {
                    if (ResPlotBox.IsVisible) ResPlotBox.Plot.SaveSvg(path, 1100, 400);
                    return true;
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(ex.Message);
                    return false;
                }
            };

            IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) QueueRefresh(); };
            Loaded += (_, _) => QueueRefresh();
            _vm.ExportRequested += (_, _) => OnExportClick();
        }

        private void OnPartsChanged(CompositionKind kind, IReadOnlyList<int> parts)
            => (kind == CompositionKind.Major ? _major : _trace).SetVisibleParts(parts);

        private void OnTableReplaced(CompositionKind kind, CompositionTable? table)
        {
            var controller = kind == CompositionKind.Major ? _major : _trace;
            if (table == null) controller.Clear();
            else controller.Write(table);
        }

        private void QueueRefresh()
        {
            if (_refreshQueued) return;
            _refreshQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                _refreshQueued = false;
                if (IsVisible) Refresh();
            }));
        }

        // ------------------------------------------------------------------ 绘制

        private void Refresh()
        {
            var vm = _vm;
            if (vm.IsDocOpen || (vm.IsCalculating && !vm.IsResultStep)) return;
            try
            {
                switch (vm.CurrentStep)
                {
                    case ClosureStep.Preprocess: DrawPreprocess(); break;
                    case ClosureStep.Denominator: DrawDenominator(); break;
                    case ClosureStep.Partition: DrawPartition(); break;
                    case ClosureStep.Result: DrawResult(); break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Closure chart refresh failed: " + ex);            }
        }

        private void DrawPreprocess()
        {
            var table = _vm.Table;
            if (table == null) return;
            ClosureCharts.ZeroBars(ZeroPlot.Plot, _vm.Schema, _vm.ZeroInfo);
            ZeroPlot.Refresh();
            ClosureCharts.RowSums(SumsPlot.Plot, table, _vm.Schema, _vm.Settings);
            SumsPlot.Refresh();
        }

        private void DrawDenominator()
        {
            if (_vm.AlrPreview is not { } alr) return;
            ClosureCharts.DenominatorBars(DenPlot.Plot, alr);
            DenPlot.Refresh();
        }

        private void OnDenominatorPlotClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_vm.AlrPreview is not { } alr) return;
            int part = HitDenominator(e, alr.PartCount);
            if (part >= 0) _vm.SelectDenominator(part);
        }

        private void OnDenominatorPlotMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_vm.AlrPreview is not { } alr) return;
            DenPlot.Cursor = HitDenominator(e, alr.PartCount) >= 0 ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        }

        private int HitDenominator(System.Windows.Input.MouseEventArgs e, int partCount)
        {
            var position = e.GetPosition(DenPlot);
            var source = System.Windows.PresentationSource.FromVisual(DenPlot);
            double dpiScale = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            var coordinates = DenPlot.Plot.GetCoordinates(new ScottPlot.Pixel(position.X * dpiScale, position.Y * dpiScale));
            return ClosureCharts.HitPart(coordinates.X, partCount);
        }

        private void DrawPartition()
        {
            BuildSbpEditor();
            var preview = _vm.IlrPreview;
            if (preview != null)
            {
                ClosureCharts.BalanceTree(PartTreePlot.Plot, preview.Tree, preview.PartNames, ClosureCharts.BalanceMeans(preview));
            }
            else
            {
                var root = new BalanceNode { Parts = [0] };
                ClosureCharts.BalanceTree(PartTreePlot.Plot, root, _vm.Schema.Parts.Select(p => p.Symbol).ToList(), null, _vm.PartitionProblemText);
            }
            PartTreePlot.Refresh();
        }

        private void DrawResult()
        {
            var result = _vm.Result;
            var table = _vm.Table;
            if (result == null || table == null) return;

            // 清除旧的图表状态，避免切换工具时图残留
            ResPlotA.Plot.Clear();
            ResPlotBox.Plot.Clear();
            CorrPlotRaw.Plot.Clear();
            CorrPlotAfter.Plot.Clear();

            switch (result)
            {
                case ClrResult clr:
                    ClosureCharts.Biplot(ResPlotA.Plot, clr, table, _vm.PcAxesIndex, _vm.ShowArrows);
                    DrawCorrelations(result);
                    break;
                case AlrResult alr:
                    SyncAlrAxes(alr);
                    ClosureCharts.AlrScatter(ResPlotA.Plot, alr, table, _vm.AlrXIndex, _vm.AlrYIndex);
                    DrawCorrelations(result);
                    break;
                case IlrResult ilr:
                    ClosureCharts.BalanceTree(ResPlotA.Plot, ilr.Tree, ilr.PartNames, ClosureCharts.BalanceMeans(ilr));
                    ClosureCharts.BalanceBoxes(ResPlotBox.Plot, ilr, table, _vm.Settings.LogName);
                    ResPlotBox.Refresh();
                    break;
            }
            ResPlotA.Refresh();

            if (!ReferenceEquals(_shownResult, result))
            {
                ClosureResultSheet.Show(ResultGrid, result, table);
                _shownResult = result;
            }
        }

        private void DrawCorrelations(LogRatioResult result)
        {
            string after = _vm.ToolShort + (result is AlrResult a ? $" ({result.PartNames[a.Denominator]})" : string.Empty);
            ClosureCharts.Correlation(CorrPlotRaw.Plot, result.RawCorrelation, result.PartCount, result.PartNames,
                GeoText.T("gchem_corr_raw", "Raw (closed)"), GeoText.F("gchem_corr_mean", "mean r = {0}", result.RawStat.Mean.ToString("0.00")));
            ClosureCharts.Correlation(CorrPlotAfter.Plot, result.Correlation, result.Dimension, result.ShortNames,
                GeoText.F("gchem_corr_after", "After {0}", after), GeoText.F("gchem_corr_mean", "mean r = {0}", result.Stat.Mean.ToString("0.00")));
            CorrPlotRaw.Refresh();
            CorrPlotAfter.Refresh();
        }

        private void SyncAlrAxes(AlrResult alr)
        {
            _syncingAxes = true;
            try
            {
                if (!_alrNames.SequenceEqual(alr.CoordinateNames))
                {
                    _alrNames = alr.CoordinateNames;
                    AlrXBox.ItemsSource = _alrNames;
                    AlrYBox.ItemsSource = _alrNames;
                }
                AlrXBox.SelectedIndex = Math.Min(_vm.AlrXIndex, _alrNames.Length - 1);
                AlrYBox.SelectedIndex = Math.Min(_vm.AlrYIndex, _alrNames.Length - 1);
            }
            finally { _syncingAxes = false; }
        }

        private void OnAlrAxisChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingAxes) return;
            if (AlrXBox.SelectedIndex >= 0) _vm.AlrXIndex = AlrXBox.SelectedIndex;
            if (AlrYBox.SelectedIndex >= 0) _vm.AlrYIndex = AlrYBox.SelectedIndex;
        }

        // ------------------------------------------------------------------ SBP 矩阵编辑器

        private void BuildSbpEditor()
        {
            var matrix = _vm.CurrentSbpMatrix;
            if (matrix == null)
            {
                SbpHost.Content = null;
                return;
            }

            var names = _vm.Schema.Parts.Select(p => p.Symbol).ToArray();
            int d = names.Length;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            for (int j = 0; j < d; j++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            for (int r = 0; r <= matrix.Length; r++) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(r == 0 ? 24 : 28) });

            TextBlock Header(string text, int column, bool mono = true)
            {
                var tb = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)new BrushConverter().ConvertFromString("#64748B")!,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    FontFamily = mono ? new FontFamily("Consolas") : new FontFamily("Segoe UI, Microsoft YaHei UI"),
                };
                Grid.SetColumn(tb, column);
                return tb;
            }

            for (int j = 0; j < d; j++) grid.Children.Add(Header(names[j], j + 1));
            grid.Children.Add(Header("+ | −", d + 1, false));

            for (int k = 0; k < matrix.Length; k++)
            {
                var label = Header("B" + (k + 1), 0);
                Grid.SetRow(label, k + 1);
                grid.Children.Add(label);

                for (int j = 0; j < d; j++)
                {
                    int value = matrix[k][j];
                    var button = new Button
                    {
                        Content = value > 0 ? "+" : value < 0 ? "−" : "·",
                        Margin = new Thickness(2),
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        Cursor = System.Windows.Input.Cursors.Hand,
                        BorderThickness = new Thickness(1),
                        Foreground = value > 0 ? Brush("#1D4F9F") : value < 0 ? Brush("#B2182B") : Brush("#A0A8B8"),
                        Background = value > 0 ? Brush("#E4EEFF") : value < 0 ? Brush("#FCE8EB") : Brush("#F6F7FA"),
                        BorderBrush = value > 0 ? Brush("#B9D0F7") : value < 0 ? Brush("#F1BCC4") : Brush("#E3E8F0"),
                        Style = (Style)FindResource("GcCellButton"),
                    };
                    int balance = k, part = j;
                    button.Click += (_, _) => _vm.CycleSbpCell(balance, part);
                    Grid.SetRow(button, k + 1);
                    Grid.SetColumn(button, j + 1);
                    grid.Children.Add(button);
                }

                int plus = matrix[k].Count(v => v > 0), minus = matrix[k].Count(v => v < 0);
                var counts = Header($"{plus} | {minus}", d + 1, false);
                counts.FontWeight = FontWeights.Normal;
                Grid.SetRow(counts, k + 1);
                grid.Children.Add(counts);
            }

            SbpHost.Content = grid;
        }

        private static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

        // ------------------------------------------------------------------ 导出

        private void OnExportClick()
        {
            if (_vm.Result == null) return;
            var window = new ClosureExportWindow(_vm) { Owner = Window.GetWindow(this) };
            window.ShowDialog();
        }

        private void OnSbpScrollPreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (!System.Windows.Input.Keyboard.IsKeyDown(System.Windows.Input.Key.LeftShift) && 
                !System.Windows.Input.Keyboard.IsKeyDown(System.Windows.Input.Key.RightShift))
                return;

            var scrollViewer = sender as ScrollViewer;
            if (scrollViewer == null) return;

            // 将垂直滚轮事件转为水平滚动
            double offset = scrollViewer.HorizontalOffset - (e.Delta > 0 ? 30 : -30);
            scrollViewer.ScrollToHorizontalOffset(Math.Max(0, Math.Min(offset, scrollViewer.ScrollableWidth)));
            e.Handled = true;
        }

        private Task ClearMajorSheet() => ClearInputSheet(_major);

        private Task ClearTraceSheet() => ClearInputSheet(_trace);

        private static async Task ClearInputSheet(ClosureSheetController sheet)
        {
            if (!await MessageHelper.ShowAsyncDialog(
                    Services.LanguageService.Instance["confirm_clear_all_data"],
                    Services.LanguageService.Instance["Cancel"],
                    Services.LanguageService.Instance["Confirm"]))
                return;

            sheet.ClearData();
            MessageHelper.Success(Services.LanguageService.Instance["all_data_cleared"]);
        }
    }
}
