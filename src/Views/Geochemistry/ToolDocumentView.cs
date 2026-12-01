using GeoChemistryNexus.Services.Geochemistry;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>工具说明文档的阅读视图：简介、示意图、原理、适用场景、输入 / 参数 / 输出表、说明、文献。</summary>
    public sealed class ToolDocumentView : UserControl
    {
        public static readonly DependencyProperty DocumentProperty =
            DependencyProperty.Register(nameof(Document), typeof(ToolDocument), typeof(ToolDocumentView),
                new PropertyMetadata(null, (d, _) => ((ToolDocumentView)d).Rebuild()));

        public ToolDocument? Document
        {
            get => (ToolDocument?)GetValue(DocumentProperty);
            set => SetValue(DocumentProperty, value);
        }

        private static readonly Brush Ink = Frozen("#1E293B");
        private static readonly Brush Body = Frozen("#334155");
        private static readonly Brush Muted = Frozen("#64748B");
        private static readonly Brush Line = Frozen("#E3E8F0");
        private static readonly Brush HeadBack = Frozen("#F5F7FA");

        private static Brush Frozen(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }

        public ToolDocumentView()
        {
            Focusable = false;
            Background = Brushes.White;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            UseLayoutRounding = true;
        }

        private static string T(string key, string fallback) => GeoText.T(key, fallback);

        private void Rebuild()
        {
            var doc = Document;
            if (doc == null)
            {
                Content = null;
                return;
            }

            var panel = new StackPanel { Margin = new Thickness(120, 28, 120, 44), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };

            panel.Children.Add(new TextBlock { Text = doc.Title, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ink, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = doc.Subtitle, FontSize = 12, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });

            if (doc.PlaceholderNotice != null)
            {
                var note = new Border
                {
                    Margin = new Thickness(0, 22, 0, 0),
                    Padding = new Thickness(16, 14, 16, 14),
                    CornerRadius = new CornerRadius(6),
                    Background = HeadBack,
                    BorderBrush = Line,
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = doc.PlaceholderNotice, Foreground = Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap },
                };
                panel.Children.Add(note);
                Content = Wrap(panel);
                return;
            }

            Heading(panel, T("gchem_doc_h_summary", "Summary"));
            panel.Children.Add(Paragraph(doc.Summary));

            var figure = doc.Tool is { } tool ? ToolFigures.Create(tool) : null;
            if (figure != null)
            {
                var frame = new Border
                {
                    Margin = new Thickness(0, 14, 0, 0),
                    Background = Brushes.White,
                    BorderBrush = Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8),
                    Child = new Viewbox { Stretch = Stretch.Uniform, MaxHeight = 220, Child = figure },
                };
                panel.Children.Add(frame);
                panel.Children.Add(new TextBlock { Text = doc.FigureCaption, FontSize = 11, Foreground = Muted, Margin = new Thickness(2, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            }

            Heading(panel, T("gchem_doc_h_principle", "Principle"));
            panel.Children.Add(new Border
            {
                Margin = new Thickness(0, 6, 0, 0),
                Padding = new Thickness(14, 10, 14, 10),
                CornerRadius = new CornerRadius(6),
                Background = HeadBack,
                Child = new TextBlock { Text = doc.Formula, FontFamily = new FontFamily("Cambria Math, Segoe UI"), FontSize = 14, Foreground = Ink, TextWrapping = TextWrapping.Wrap },
            });
            panel.Children.Add(Paragraph(doc.Explanation));

            Heading(panel, T("gchem_doc_h_scenes", "Use cases"));
            foreach (string scene in doc.Scenes) panel.Children.Add(Bullet("•", scene));

            foreach (var block in doc.ExtraBlocks)
            {
                Heading(panel, block.Title);
                if (block.Items != null)
                    for (int i = 0; i < block.Items.Length; i++) panel.Children.Add(Bullet((i + 1) + ".", block.Items[i]));
                if (block.Table != null) panel.Children.Add(Table(block.Table));
            }

            if (doc.Inputs != null) { Heading(panel, T("gchem_doc_h_inputs", "Input data")); panel.Children.Add(Table(doc.Inputs)); }
            if (doc.Parameters != null) { Heading(panel, T("gchem_doc_h_params", "Parameters")); panel.Children.Add(Table(doc.Parameters)); }
            if (doc.Outputs != null) { Heading(panel, T("gchem_doc_h_outputs", "Output")); panel.Children.Add(Table(doc.Outputs)); }

            if (doc.Notes.Length > 0)
            {
                Heading(panel, T("gchem_doc_h_notes", "Notes"));
                for (int i = 0; i < doc.Notes.Length; i++) panel.Children.Add(Bullet((i + 1) + ".", doc.Notes[i]));
            }

            if (!string.IsNullOrWhiteSpace(doc.Reference))
            {
                Heading(panel, T("gchem_doc_h_reference", "References"));
                panel.Children.Add(new TextBlock { Text = doc.Reference, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 19 });
            }

            Content = Wrap(panel);
        }

        private static ScrollViewer Wrap(FrameworkElement content) => new()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content,
        };

        private static void Heading(Panel panel, string text) => panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ink,
            Margin = new Thickness(0, 22, 0, 0),
        });

        private static TextBlock Paragraph(string text) => new()
        {
            Text = text,
            FontSize = 13,
            Foreground = Body,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 21,
            Margin = new Thickness(0, 8, 0, 0),
        };

        private static Grid Bullet(string marker, string text)
        {
            var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(new TextBlock { Text = marker, FontSize = 13, Foreground = Muted });
            var body = new TextBlock { Text = text, FontSize = 13, Foreground = Body, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
            Grid.SetColumn(body, 1);
            grid.Children.Add(body);
            return grid;
        }

        private static Border Table(DocTable table)
        {
            var grid = new Grid();
            double[] widths = [1.1, 1.2, 3.2];
            for (int c = 0; c < table.Head.Length; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[Math.Min(c, widths.Length - 1)], GridUnitType.Star) });

            void Cell(int row, int col, string text, bool head)
            {
                var border = new Border
                {
                    Padding = new Thickness(10, 7, 10, 7),
                    Background = head ? HeadBack : Brushes.White,
                    BorderBrush = Line,
                    BorderThickness = new Thickness(0, 0, col < table.Head.Length - 1 ? 1 : 0, 1),
                    Child = new TextBlock
                    {
                        Text = text,
                        FontSize = 12,
                        FontWeight = head || col == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = head ? Muted : (col == 0 ? Ink : Body),
                        TextWrapping = TextWrapping.Wrap,
                        LineHeight = 19,
                    },
                };
                Grid.SetRow(border, row);
                Grid.SetColumn(border, col);
                grid.Children.Add(border);
            }

            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < table.Head.Length; c++) Cell(0, c, table.Head[c], true);
            for (int r = 0; r < table.Rows.Length; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int c = 0; c < table.Head.Length; c++)
                    Cell(r + 1, c, c < table.Rows[r].Length ? table.Rows[r][c] : "", false);
            }

            return new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                BorderBrush = Line,
                BorderThickness = new Thickness(1, 1, 1, 0),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true,
                Child = grid,
            };
        }
    }

    /// <summary>说明文档里的示意图（520×200 的小画布）。</summary>
    internal static class ToolFigures
    {
        private static readonly Brush Grey = Brush("#9AA3B2");
        private static readonly Brush Accent = Brush("#3C4A98");
        private static readonly Brush Pink = Brush("#C8245F");
        private static readonly Brush Orange = Brush("#E0892B");
        private static readonly Brush Ink = Brush("#263549");
        private static readonly Brush Muted = Brush("#66768B");

        private static Brush Brush(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        private static readonly double[] Bars = [50, 22, 14, 9, 5];

        public static FrameworkElement? Create(GeochemistryTool tool) => tool switch
        {
            GeochemistryTool.Clr => Clr(),
            GeochemistryTool.Alr => Alr(),
            GeochemistryTool.Ilr => Ilr(),
            _ => null,
        };

        private static Canvas NewCanvas() => new() { Width = 520, Height = 200, Background = Brushes.White };

        private static void Rect(Canvas c, double x, double y, double w, double h, Brush fill, double opacity = 1)
        {
            var r = new Rectangle { Width = Math.Max(w, 0), Height = Math.Max(h, 0), Fill = fill, Opacity = opacity };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            c.Children.Add(r);
        }

        private static void Line(Canvas c, double x1, double y1, double x2, double y2, Brush stroke, double thickness = 1)
            => c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, StrokeThickness = thickness });

        private static void Text(Canvas c, double x, double y, string text, Brush color, double size = 11, bool center = true, bool bold = false)
        {
            var tb = new TextBlock { Text = text, FontSize = size, Foreground = color, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(tb, center ? x - tb.DesiredSize.Width / 2 : x);
            Canvas.SetTop(tb, y - tb.DesiredSize.Height / 2);
            c.Children.Add(tb);
        }

        private static void Arrow(Canvas c)
        {
            Line(c, 246, 100, 284, 100, Accent, 2);
            Line(c, 275, 94, 284, 100, Accent, 2);
            Line(c, 275, 106, 284, 100, Accent, 2);
        }

        private static FrameworkElement Clr()
        {
            var c = NewCanvas();
            Text(c, 125, 22, GeoText.T("gchem_fig_closed", "Closed composition (Σ = 100)"), Muted);
            Text(c, 400, 22, GeoText.T("gchem_fig_clr", "CLR (Σ = 0)"), Muted);
            for (int i = 0; i < Bars.Length; i++) Rect(c, 44 + i * 36, 170 - Bars[i] * 2.6, 26, Bars[i] * 2.6, Grey);
            Line(c, 34, 170, 226, 170, Grey);
            Arrow(c);
            Text(c, 265, 88, "ln(x / g)", Accent);
            Line(c, 304, 104, 500, 104, Grey);
            var logs = Bars.Select(b => Math.Log(b)).ToArray();
            double mean = logs.Average();
            for (int i = 0; i < logs.Length; i++)
            {
                double v = logs[i] - mean, h = v * 30;
                Rect(c, 316 + i * 36, v > 0 ? 104 - h : 104, 26, Math.Abs(h), v > 0 ? Accent : Pink, 0.85);
            }
            return c;
        }

        private static FrameworkElement Alr()
        {
            var c = NewCanvas();
            Text(c, 125, 22, GeoText.T("gchem_fig_closed", "Closed composition (Σ = 100)"), Muted);
            Text(c, 400, 22, "ALR: ln(xᵢ / x_D)", Muted);
            for (int i = 0; i < Bars.Length; i++) Rect(c, 44 + i * 36, 170 - Bars[i] * 2.6, 26, Bars[i] * 2.6, i == 4 ? Orange : Grey);
            Line(c, 34, 170, 226, 170, Grey);
            Text(c, 188, 186, GeoText.T("gchem_fig_denominator", "denominator x_D"), Orange);
            Arrow(c);
            Line(c, 304, 170, 500, 170, Grey);
            for (int i = 0; i < 4; i++)
            {
                double h = Math.Log(Bars[i] / 5) * 34;
                Rect(c, 316 + i * 44, 170 - h, 30, h, Accent, 0.85);
            }
            return c;
        }

        private static FrameworkElement Ilr()
        {
            var c = NewCanvas();
            (double X, string Name)[] leaves = [(60, "SiO₂"), (130, "Al₂O₃"), (230, "Fe"), (300, "Mg"), (370, "Ca")];
            // 树的连线
            void Path(params (double X, double Y)[] pts)
            {
                for (int i = 0; i < pts.Length - 1; i++) Line(c, pts[i].X, pts[i].Y, pts[i + 1].X, pts[i + 1].Y, Grey, 1.6);
            }
            Path((60, 170), (60, 120), (130, 120), (130, 170));
            Path((95, 120), (95, 108));
            Path((300, 170), (300, 120), (370, 120), (370, 170));
            Path((335, 120), (335, 104));
            Path((230, 170), (230, 104), (335, 104));
            Path((95, 108), (95, 50), (282, 50), (282, 104));
            (double X, double Y, int K)[] nodes = [(95, 108, 2), (335, 104, 4), (282, 104, 3), (189, 50, 1)];
            foreach (var (x, y, k) in nodes)
            {
                var e = new Ellipse { Width = 20, Height = 20, Fill = Brushes.White, Stroke = Accent, StrokeThickness = 1.6 };
                Canvas.SetLeft(e, x - 10);
                Canvas.SetTop(e, y - 10);
                c.Children.Add(e);
                Text(c, x, y, "B" + k, Accent, 9, true, true);
            }
            foreach (var (x, name) in leaves) Text(c, x, 186, name, Ink);
            Text(c, 402, 60, "bₖ = √(rs/(r+s))", Accent, 11, false);
            Text(c, 402, 78, "· ln( g(x₊) / g(x₋) )", Accent, 11, false);
            Text(c, 402, 104, GeoText.T("gchem_fig_ilr_1", "D parts → D−1 balances"), Muted, 11, false);
            Text(c, 402, 122, GeoText.T("gchem_fig_ilr_2", "basis vectors are orthonormal"), Muted, 11, false);
            return c;
        }
    }
}
