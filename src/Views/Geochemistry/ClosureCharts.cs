using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using ScottPlot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>闭合效应校正各步骤的图表：全部用 ScottPlot 绘制，只负责画图，不保存状态。</summary>
    public static class ClosureCharts
    {
        private static readonly Color Ink = Color.FromHex("#263549");
        private static readonly Color Muted = Color.FromHex("#66768B");
        private static readonly Color Grid = Color.FromHex("#EEF0F4");
        private static readonly Color Neutral = Color.FromHex("#C5CBD6");
        private static readonly Color Good = Color.FromHex("#2A9D8F");
        private static readonly Color Warn = Color.FromHex("#E0A93B");
        private static string? _font;
        private static string? _fontText;

        /// <summary>图里要显示的字符（中文、上下标、希腊字母）都能用的字体。</summary>
        private static string FontName
        {
            get
            {
                string probe = GeoText.IsChinese ? "中文样品成分₂₃⁶κδ√Σ" : "κδ₂₃⁶√Σ";
                if (_font == null || _fontText != probe)
                {
                    _fontText = probe;
                    _font = PickFont(probe);
                }
                return _font;
            }
        }

        /// <summary>优先挑一个能完整显示 probe 的常见字体；都不行再交给 ScottPlot 自动检测。</summary>
        private static string PickFont(string probe)
        {
            // 上下标、希腊字母这类字符由 Label() 按文本逐个回退到合适字体，这里只需要保证中文正文完整。
            string cjk = new string(probe.Where(c => c >= 0x4E00 && c <= 0x9FFF).ToArray());
            string[] candidates = { "Microsoft YaHei UI", "Microsoft YaHei", "SimSun", "DengXian" };
            foreach (string name in candidates)
            {
                try
                {
                    using var face = SkiaSharp.SKTypeface.FromFamilyName(name);
                    if (face != null && string.Equals(face.FamilyName, name, StringComparison.OrdinalIgnoreCase)
                        && (cjk.Length == 0 || face.ContainsGlyphs(cjk)))
                        return name;
                }
                catch
                {
                    // 忽略，试下一个
                }
            }
            return DiagramFontHelper.Detect(probe);
        }

        /// <summary>清空并套用统一外观。</summary>
        public static void Prepare(Plot plot, bool showAxes = true)
        {
            plot.Clear();
            plot.Legend.IsVisible = false;
            // 不用 plot.Font.Set：它之后再给刻度单独换字体会不生效（成分符号的下标会显示成方框）。
            string font = FontName;
            plot.Axes.Title.Label.FontName = font;
            foreach (var axis in new ScottPlot.IAxis[] { plot.Axes.Bottom, plot.Axes.Left, plot.Axes.Right, plot.Axes.Top })
            {
                axis.Label.FontName = font;
                axis.Label.Bold = false;
                axis.TickLabelStyle.FontName = font;
            }
            // 每次绘制都显式恢复坐标轴可见性：平衡树会隐藏坐标轴，不重置的话切到其他图时坐标轴会丢失。
            plot.Axes.Bottom.IsVisible = showAxes;
            plot.Axes.Left.IsVisible = showAxes;
            plot.Axes.Title.IsVisible = showAxes;
            plot.FigureBackground.Color = Colors.White;
            plot.DataBackground.Color = Colors.White;
            plot.Grid.MajorLineColor = Grid;
            plot.Axes.Title.Label.Text = string.Empty;
            plot.Axes.Bottom.Label.Text = string.Empty;
            plot.Axes.Left.Label.Text = string.Empty;
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic();
            plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic();
            plot.Axes.Bottom.TickLabelStyle.Rotation = 0;
            plot.Axes.Bottom.TickLabelStyle.Alignment = Alignment.UpperCenter;
            plot.Axes.Left.TickLabelStyle.Alignment = Alignment.MiddleRight;
            plot.Axes.Bottom.Label.FontSize = 14;
            plot.Axes.Left.Label.FontSize = 14;
            plot.Axes.Title.Label.FontSize = 15;
            plot.Axes.Bottom.TickLabelStyle.FontSize = 13;
            plot.Axes.Left.TickLabelStyle.FontSize = 13;
            plot.Axes.Title.Label.Bold = true;
            plot.Axes.Title.Label.ForeColor = Ink;
            plot.Axes.Bottom.Label.ForeColor = Muted;
            plot.Axes.Left.Label.ForeColor = Muted;
            plot.Layout.Default();
            if (!showAxes) plot.Layout.Frameless();
        }

        /// <summary>主题强调色（取自应用资源 ThemeAccentBrush）。</summary>
        private static Color Accent =>
            System.Windows.Application.Current?.TryFindResource("ThemeAccentBrush") is System.Windows.Media.SolidColorBrush brush
                ? new Color(brush.Color.R, brush.Color.G, brush.Color.B)
                : Color.FromHex("#3C4A98");

        private static ScottPlot.Plottables.Text Label(Plot plot, string text, double x, double y, Color color, float size = 11, bool bold = false, Alignment alignment = Alignment.MiddleCenter, float rotation = 0)
        {
            var t = plot.Add.Text(text, x, y);
            t.LabelFontSize = size;
            t.LabelFontColor = color;
            t.LabelBold = bold;
            t.LabelAlignment = alignment;
            t.LabelRotation = rotation;
            t.LabelFontName = DiagramFontHelper.Resolve(FontName, text);
            return t;
        }

        private static void ManualBottomTicks(Plot plot, IReadOnlyList<string> labels, double firstPosition = 0, double step = 1)
        {
            var ticks = new ScottPlot.TickGenerators.NumericManual();
            for (int i = 0; i < labels.Count; i++) ticks.AddMajor(firstPosition + i * step, labels[i]);
            plot.Axes.Bottom.TickGenerator = ticks;
            TickFont(plot.Axes.Bottom, labels);
        }

        /// <summary>刻度文字（成分符号含上下标）按内容选字体，避免中文字体缺少下标字形而显示方框。</summary>
        private static void TickFont(ScottPlot.IAxis axis, IEnumerable<string> labels) =>
            axis.TickLabelStyle.FontName = DiagramFontHelper.Resolve(FontName, string.Concat(labels));

        private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

        private static string GroupName(CompositionTable table, int group) =>
            group >= 0 && group < table.Groups.Count ? table.Groups[group].Name : string.Empty;

        private static Color GroupColor(CompositionTable table, int group) =>
            group >= 0 && group < table.Groups.Count ? Color.FromHex(table.Groups[group].ColorHex) : Color.FromHex(ClosurePalette.Group[^1]);

        // ------------------------------------------------------------------ 预处理

        public static void ZeroBars(Plot plot, CompositionSchema schema, ZeroSummary zeros)
        {
            Prepare(plot);
            plot.Axes.Title.Label.Text = GeoText.T("gchem_chart_zero_title", "Zeros (below detection) per part");
            int d = schema.PartCount;
            double max = Math.Max(3, zeros.PerPart.Max()) * 1.25;
            var bars = plot.Add.Bars(zeros.PerPart.Select(v => (double)v).ToArray());
            for (int i = 0; i < d; i++)
            {
                bars.Bars[i].FillColor = zeros.PerPart[i] > 0 ? Warn : Color.FromHex("#DDE2EA");
                bars.Bars[i].Size = 0.6;
                if (zeros.PerPart[i] > 0)
                    Label(plot, zeros.PerPart[i].ToString(CultureInfo.InvariantCulture), i, zeros.PerPart[i] + max * 0.03, Color.FromHex("#8A5A0B"), 15, true, Alignment.LowerCenter);
            }
            ManualBottomTicks(plot, schema.Parts.Select(p => p.Symbol).ToList());
            plot.Axes.SetLimits(-0.6, d - 0.4, 0, max);
            if (zeros.Total == 0) Label(plot, GeoText.T("gchem_chart_no_zeros", "No zeros"), (d - 1) / 2.0, max / 2, Good, 17);
        }

        public static void RowSums(Plot plot, CompositionTable table, CompositionSchema schema, ClosureSettings settings)
        {
            Prepare(plot);
            plot.Axes.Title.Label.Text = GeoText.T("gchem_chart_sums_title", "Distribution of sample totals (before zero replacement)");
            plot.Axes.Bottom.Label.Text = GeoText.F("gchem_chart_sums_axis", "Total ({0})", schema.Unit);
            int n = table.Count, d = table.PartCount;
            var sums = new double[n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < d; j++) sums[i] += table.Values[i * d + j];

            double lo = sums.Min(), hi = sums.Max();
            double span = Math.Max(hi - lo, Math.Max(hi, 1e-9) * 0.004);
            const int bins = 16;
            var counts = new double[bins];
            foreach (double s in sums) counts[Math.Min(bins - 1, (int)Math.Floor((s - lo) / span * bins))]++;
            double width = span / bins;
            var bars = plot.Add.Bars(counts);
            for (int i = 0; i < bins; i++)
            {
                bars.Bars[i].Position = lo + (i + 0.5) * width;
                bars.Bars[i].Size = width * 0.94;
                bars.Bars[i].FillColor = Color.FromHex("#9AA7D6");
            }
            double x0 = lo - span * 0.25, x1 = hi + span * 0.25;
            if (settings.Reclose && settings.Kappa >= x0 && settings.Kappa <= x1)
            {
                var line = plot.Add.VerticalLine(settings.Kappa);
                line.Color = Accent;
                line.LineWidth = 1.5f;
                line.LinePattern = LinePattern.Dashed;
                Label(plot, "κ", settings.Kappa, counts.Max() * 1.2 * 0.96, Accent, 16, true, Alignment.UpperLeft);
            }
            plot.Axes.SetLimits(x0, x1, 0, counts.Max() * 1.2);
        }

        // ------------------------------------------------------------------ ALR 分母

        /// <summary>作分母时的对数比总方差柱状图；点击柱子由视图换分母。</summary>
        public static void DenominatorBars(Plot plot, AlrResult result)
        {
            Prepare(plot);
            plot.Axes.Bottom.Label.Text = GeoText.T("gchem_chart_den_axis", "Total log-ratio variance when used as denominator (smaller = more stable)");
            int d = result.PartCount;
            double max = result.DenominatorScores.Max() * 1.2;

            // 最优列的浅绿色底：先画底色，柱子和文字压在它上面。
            int best0 = result.BestDenominator;
            var band = plot.Add.Rectangle(best0 - 0.5, best0 + 0.5, -max * 0.12, max);
            band.FillColor = Good.WithAlpha(0.12);
            band.LineWidth = 0;

            var bars = plot.Add.Bars(result.DenominatorScores);
            for (int i = 0; i < d; i++)
            {
                bool current = i == result.Denominator, best = i == result.BestDenominator;
                var bar = bars.Bars[i];
                bar.Size = 0.62;
                bar.FillColor = current ? Accent : Neutral;
                Label(plot, result.DenominatorScores[i].ToString("0.0", CultureInfo.CurrentCulture), i, result.DenominatorScores[i] + max * 0.015, Ink, 16, true, Alignment.LowerCenter);
                if (best) Label(plot, "★ " + GeoText.T("gchem_chart_best", "Best"), i, -max * 0.07, Good, 17, true, Alignment.MiddleCenter);
                if (current) Label(plot, GeoText.T("gchem_chart_denominator", "Denominator"), i, max * 0.97, Accent, 17, true, Alignment.UpperCenter);
            }
            ManualBottomTicks(plot, result.PartNames);
            plot.Axes.SetLimits(-0.6, d - 0.4, -max * 0.12, max);
        }

        /// <summary>柱子序号：把点击位置换算成成分序号，没点中返回 -1。</summary>
        public static int HitPart(double x, int partCount)
        {
            int i = (int)Math.Round(x);
            return i >= 0 && i < partCount && Math.Abs(x - i) <= 0.5 ? i : -1;
        }

        // ------------------------------------------------------------------ CLR 双标图

        public static void Biplot(Plot plot, ClrResult result, CompositionTable table, int axesIndex, bool arrows)
        {
            Prepare(plot);
            int[][] pairs = [[0, 1], [0, 2], [1, 2]];
            int a = pairs[axesIndex][0], b = pairs[axesIndex][1];
            var pca = result.Pca;
            int n = result.Count, d = result.PartCount;

            double xmin = double.MaxValue, xmax = double.MinValue, ymin = double.MaxValue, ymax = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                double x = pca.Scores[i * 3 + a], y = pca.Scores[i * 3 + b];
                xmin = Math.Min(xmin, x); xmax = Math.Max(xmax, x);
                ymin = Math.Min(ymin, y); ymax = Math.Max(ymax, y);
            }
            double px = Math.Max(xmax - xmin, 1e-9) * 0.14, py = Math.Max(ymax - ymin, 1e-9) * 0.14;
            xmin -= px; xmax += px; ymin -= py; ymax += py;

            AddGroupedPoints(plot, table, result.Prepared.Rows, i => (pca.Scores[i * 3 + a], pca.Scores[i * 3 + b]));

            var zeroX = plot.Add.HorizontalLine(0);
            zeroX.Color = Color.FromHex("#D5DAE3"); zeroX.LineWidth = 1; zeroX.LinePattern = LinePattern.Dashed;
            var zeroY = plot.Add.VerticalLine(0);
            zeroY.Color = Color.FromHex("#D5DAE3"); zeroY.LineWidth = 1; zeroY.LinePattern = LinePattern.Dashed;

            if (arrows)
            {
                double sx = Math.Sqrt(Math.Max(pca.Eigenvalues[a], 0)), sy = Math.Sqrt(Math.Max(pca.Eigenvalues[b], 0));
                double half = Math.Min(xmax - xmin, ymax - ymin) / 2 * 0.7;
                double longest = 1e-9;
                for (int j = 0; j < d; j++) longest = Math.Max(longest, Hypot(pca.Loadings[j, a] * sx, pca.Loadings[j, b] * sy));
                double k = half / longest;
                for (int j = 0; j < d; j++)
                {
                    double tx = pca.Loadings[j, a] * sx * k, ty = pca.Loadings[j, b] * sy * k;
                    var arrow = plot.Add.Arrow(new Coordinates(0, 0), new Coordinates(tx, ty));
                    arrow.ArrowLineColor = Ink;
                    arrow.ArrowFillColor = Ink;
                    arrow.ArrowWidth = 1.1f;
                    arrow.ArrowheadLength = 7f;
                    arrow.ArrowheadWidth = 5f;
                    double len = Math.Max(Hypot(tx, ty), 1e-9);
                    double lx = tx + tx / len * (xmax - xmin) * 0.02, ly = ty + ty / len * (ymax - ymin) * 0.03;
                    Label(plot, result.PartNames[j], lx, ly, Ink, 16f, true, tx < 0 ? Alignment.MiddleRight : Alignment.MiddleLeft);
                }
            }

            plot.Axes.Bottom.Label.Text = $"PC{a + 1} ({pca.VarianceShare(a) * 100:0.0}%)";
            plot.Axes.Left.Label.Text = $"PC{b + 1} ({pca.VarianceShare(b) * 100:0.0}%)";
            plot.Axes.SetLimits(xmin, xmax, ymin, ymax);
            ShowGroupLegend(plot, table, result.Prepared.Rows);
        }

        // ------------------------------------------------------------------ ALR 散点

        public static void AlrScatter(Plot plot, AlrResult result, CompositionTable table, int xAxis, int yAxis)
        {
            Prepare(plot);
            int k = result.Dimension;
            xAxis = Math.Clamp(xAxis, 0, k - 1);
            yAxis = Math.Clamp(yAxis, 0, k - 1);
            AddGroupedPoints(plot, table, result.Prepared.Rows, i => (result.Y[i * k + xAxis], result.Y[i * k + yAxis]));
            plot.Axes.Bottom.Label.Text = result.CoordinateNames[xAxis];
            plot.Axes.Left.Label.Text = result.CoordinateNames[yAxis];
            plot.Axes.AutoScale();
            plot.Axes.Margins(0.08, 0.08);
            ShowGroupLegend(plot, table, result.Prepared.Rows);
        }

        private static void AddGroupedPoints(Plot plot, CompositionTable table, int[] rows, Func<int, (double X, double Y)> point)
        {
            var byGroup = new Dictionary<int, (List<double> X, List<double> Y)>();
            for (int i = 0; i < rows.Length; i++)
            {
                int g = table.GroupIndex[rows[i]];
                if (!byGroup.TryGetValue(g, out var list)) byGroup[g] = list = ([], []);
                var (x, y) = point(i);
                list.X.Add(x);
                list.Y.Add(y);
            }
            foreach (var (g, list) in byGroup.OrderBy(p => p.Key))
            {
                var scatter = plot.Add.ScatterPoints(list.X.ToArray(), list.Y.ToArray());
                scatter.Color = GroupColor(table, g).WithAlpha(0.78);
                scatter.MarkerSize = 7;
                scatter.MarkerShape = MarkerShape.FilledCircle;
                scatter.LegendText = GroupName(table, g);
            }
        }

        private static void ShowGroupLegend(Plot plot, CompositionTable table, int[] rows)
        {
            if (table.Groups.Count == 0) return;
            plot.Legend.IsVisible = true;
            plot.Legend.Alignment = Alignment.UpperLeft;
            plot.Legend.FontName = FontName;
            plot.Legend.FontSize = 15;
            plot.Legend.ShadowColor = Colors.Transparent;
            plot.Legend.ShadowOffset = new PixelOffset(0, 0);
            plot.Legend.BackgroundColor = Colors.White.WithAlpha(0.85);
            plot.Legend.OutlineColor = Colors.Transparent;
        }

        // ------------------------------------------------------------------ 相关矩阵

        /// <summary>单个相关矩阵热图（行 0 在最上方）。</summary>
        public static void Correlation(Plot plot, double[] matrix, int size, IReadOnlyList<string> names, string title, string footer)
        {
            Prepare(plot);
            plot.Axes.Title.Label.Text = title;
            plot.Axes.Title.Label.FontSize = 12;
            for (int i = 0; i < size; i++)
            {
                for (int j = 0; j < size; j++)
                {
                    double v = Math.Clamp(matrix[i * size + j], -1, 1);
                    double y = size - 1 - i;
                    var rect = plot.Add.Rectangle(j - 0.48, j + 0.48, y - 0.48, y + 0.48);
                    rect.FillColor = Diverging(v);
                    rect.LineWidth = 0;
                    if (size <= 13 && i != j)
                    {
                        string text = v.ToString("0.00", CultureInfo.InvariantCulture).Replace("0.", ".");
                        Label(plot, text, j, y, Math.Abs(v) > 0.55 ? Colors.White : Color.FromHex("#333333"), 12);
                    }
                }
            }
            var xt = new ScottPlot.TickGenerators.NumericManual();
            var yt = new ScottPlot.TickGenerators.NumericManual();
            for (int i = 0; i < size; i++)
            {
                xt.AddMajor(i, names[i]);
                yt.AddMajor(size - 1 - i, names[i]);
            }
            plot.Axes.Bottom.TickGenerator = xt;
            plot.Axes.Left.TickGenerator = yt;
            TickFont(plot.Axes.Bottom, names);
            TickFont(plot.Axes.Left, names);
            plot.Axes.Bottom.TickLabelStyle.Rotation = -45;
            plot.Axes.Bottom.TickLabelStyle.Alignment = Alignment.MiddleRight;
            plot.Axes.Bottom.TickLabelStyle.FontSize = 10;
            plot.Axes.Left.TickLabelStyle.FontSize = 10;
            plot.Axes.Bottom.Label.Text = footer;
            plot.Grid.IsVisible = false;
            plot.Axes.SetLimits(-0.6, size - 0.4, -0.6, size - 0.4);
            plot.Axes.SquareUnits();
        }

        /// <summary>蓝（负相关）— 近白（0）— 红（正相关）。</summary>
        private static Color Diverging(double v)
        {
            var neg = (R: 0x21, G: 0x66, B: 0xAC);
            var mid = (R: 0xF7, G: 0xF7, B: 0xF7);
            var pos = (R: 0xB2, G: 0x18, B: 0x2B);
            var (from, to, t) = v < 0 ? (neg, mid, v + 1) : (mid, pos, v);
            byte Mix(int a, int b) => (byte)Math.Round(a + (b - a) * t);
            return new Color(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
        }

        // ------------------------------------------------------------------ ILR

        /// <summary>平衡树。<paramref name="means"/> 不为 null 时在节点旁标注该平衡的样品均值。</summary>
        public static void BalanceTree(Plot plot, BalanceNode root, IReadOnlyList<string> partNames, double[]? means, string? error = null)
        {
            Prepare(plot, showAxes: false);
            plot.Grid.IsVisible = false;
            if (error != null)
            {
                Label(plot, error, 0, 0, Color.FromHex("#B2182B"), 12);
                plot.Axes.SetLimits(-1, 1, -1, 1);
                return;
            }

            var leaves = new List<BalanceNode>();
            var depth = new Dictionary<BalanceNode, int>();
            int maxDepth = 0;
            void Walk(BalanceNode n, int level)
            {
                depth[n] = level;
                maxDepth = Math.Max(maxDepth, level);
                if (n.IsLeaf) { leaves.Add(n); return; }
                Walk(n.Plus!, level + 1);
                Walk(n.Minus!, level + 1);
            }
            Walk(root, 0);

            int d = leaves.Count;
            var x = new Dictionary<BalanceNode, double>();
            var y = new Dictionary<BalanceNode, double>();
            for (int i = 0; i < d; i++) { x[leaves[i]] = i; y[leaves[i]] = 0; }
            void Place(BalanceNode n)
            {
                if (n.IsLeaf) return;
                Place(n.Plus!); Place(n.Minus!);
                x[n] = (x[n.Plus!] + x[n.Minus!]) / 2;
                y[n] = maxDepth - depth[n];
            }
            Place(root);

            void Edges(BalanceNode n)
            {
                if (n.IsLeaf) return;
                foreach (var child in new[] { n.Plus!, n.Minus! })
                {
                    var h = plot.Add.Line(x[n], y[n], x[child], y[n]);
                    h.Color = Color.FromHex("#9AA3B2"); h.LineWidth = 1.6f;
                    var v = plot.Add.Line(x[child], y[n], x[child], y[child]);
                    v.Color = Color.FromHex("#9AA3B2"); v.LineWidth = 1.6f;
                    Edges(child);
                }
            }
            Edges(root);

            void Nodes(BalanceNode n)
            {
                if (n.IsLeaf) return;
                var marker = plot.Add.Marker(x[n], y[n], MarkerShape.FilledCircle, 22, Accent);
                Label(plot, "B" + (n.Balance + 1), x[n], y[n], Colors.White, 15, true);
                if (means != null && n.Balance >= 0 && n.Balance < means.Length)
                {
                    double m = means[n.Balance];
                    Label(plot, "μ " + (m >= 0 ? "+" : "") + m.ToString("0.00", CultureInfo.InvariantCulture), x[n] + 0.17, y[n], Muted, 15, false, Alignment.MiddleLeft);
                }
                Nodes(n.Plus!); Nodes(n.Minus!);
            }
            Nodes(root);

            for (int i = 0; i < d; i++)
                Label(plot, partNames[leaves[i].Part], i, -0.12 - (i % 2) * 0.17, Ink, 16, true, Alignment.UpperCenter);

            double top = Math.Max(maxDepth, 1);
            plot.Axes.SetLimits(-0.7, d - 0.3, -0.7, top + 0.45);
        }

        /// <summary>各平衡按分组的箱线图（横向，须为 P5–P95）。</summary>
        public static void BalanceBoxes(Plot plot, IlrResult result, CompositionTable table, string logName)
        {
            Prepare(plot);
            int k = result.Dimension, n = result.Count;
            var groupIds = Enumerable.Range(0, n).Select(i => table.GroupIndex[result.Prepared.Rows[i]]).Distinct().OrderBy(g => g).ToList();
            int gc = groupIds.Count;
            double lo = double.MaxValue, hi = double.MinValue;
            double rowHeight = 1.0;
            double bh = Math.Min(0.16, (rowHeight - 0.14) / (gc + 0.3));

            for (int b = 0; b < k; b++)
            {
                double yc = k - 1 - b;
                for (int gi = 0; gi < gc; gi++)
                {
                    int g = groupIds[gi];
                    var values = new List<double>();
                    for (int i = 0; i < n; i++)
                        if (table.GroupIndex[result.Prepared.Rows[i]] == g) values.Add(result.Y[i * k + b]);
                    if (values.Count == 0) continue;
                    values.Sort();
                    double p5 = ClosureMath.Quantile(values, 0.05), q1 = ClosureMath.Quantile(values, 0.25),
                           md = ClosureMath.Quantile(values, 0.5), q3 = ClosureMath.Quantile(values, 0.75), p95 = ClosureMath.Quantile(values, 0.95);
                    lo = Math.Min(lo, p5); hi = Math.Max(hi, p95);
                    double y = yc + (gc - 1) / 2.0 * (bh + 0.03) - gi * (bh + 0.03);
                    var color = GroupColor(table, g);

                    var whisker = plot.Add.Line(p5, y, p95, y);
                    whisker.Color = color; whisker.LineWidth = 1.2f;
                    var box = plot.Add.Rectangle(q1, q3, y - bh / 2, y + bh / 2);
                    box.FillColor = color.WithAlpha(0.5);
                    box.LineColor = color;
                    box.LineWidth = 1;
                    var median = plot.Add.Line(md, y - bh / 2, md, y + bh / 2);
                    median.Color = color; median.LineWidth = 2.2f;
                }
            }

            if (lo > hi) { lo = -1; hi = 1; }
            double pad = Math.Max(hi - lo, 1e-9) * 0.06;
            lo -= pad; hi += pad;
            if (lo < 0 && hi > 0)
            {
                var zero = plot.Add.VerticalLine(0);
                zero.Color = Color.FromHex("#9AA3B2"); zero.LineWidth = 1; zero.LinePattern = LinePattern.Dashed;
            }

            var yt = new ScottPlot.TickGenerators.NumericManual();
            for (int b = 0; b < k; b++) yt.AddMajor(k - 1 - b, "B" + (b + 1));
            plot.Axes.Left.TickGenerator = yt;
            plot.Axes.Bottom.Label.Text = GeoText.F("gchem_chart_balance_axis", "Balance value ({0} scale)", logName);
            plot.Axes.SetLimits(lo, hi, -0.6, k - 0.4);

            // 图例：每个分组用一个空散点占位。
            foreach (int g in groupIds)
            {
                var proxy = plot.Add.ScatterPoints(Array.Empty<double>(), Array.Empty<double>());
                proxy.Color = GroupColor(table, g);
                proxy.MarkerSize = 8;
                proxy.LegendText = GroupName(table, g);
            }
            ShowGroupLegend(plot, table, result.Prepared.Rows);
            plot.Legend.Alignment = Alignment.UpperRight;
        }

        /// <summary>每个平衡在全部样品上的均值，供平衡树标注。</summary>
        public static double[] BalanceMeans(IlrResult result)
        {
            int k = result.Dimension, n = result.Count;
            var means = new double[k];
            for (int b = 0; b < k; b++)
            {
                double s = 0;
                for (int i = 0; i < n; i++) s += result.Y[i * k + b];
                means[b] = s / n;
            }
            return means;
        }
    }
}

