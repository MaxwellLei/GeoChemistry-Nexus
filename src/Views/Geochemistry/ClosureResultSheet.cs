using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using System.Globalization;
using unvell.ReoGrid;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>结果页的坐标表（只读）：分类、样品与各坐标（行号由行头显示）；CLR 额外给出每个样品的 Σ。</summary>
    public static class ClosureResultSheet
    {
        private const int MetaColumns = 2;

        public static void Initialize(ReoGridControl grid)
        {
            grid.SetSettings(WorkbookSettings.View_ShowSheetTabControl, false);
            var sheet = grid.CurrentWorksheet;
            sheet.SetSettings(WorksheetSettings.View_ShowColumnHeader, true);
            sheet.SetSettings(WorksheetSettings.Edit_Readonly, true);
            ReoGridTableAppearance.ApplyCellDefaults(sheet);
        }

        public static void Show(ReoGridControl grid, LogRatioResult? result, CompositionTable? table)
        {
            var sheet = grid.CurrentWorksheet;
            sheet.SetSettings(WorksheetSettings.Edit_Readonly, false);
            try
            {
                sheet.Reset();
                if (result == null || table == null)
                {
                    sheet.Resize(1, 1);
                    return;
                }

                bool clr = result is ClrResult;
                int k = result.Dimension, n = result.Count;
                int columns = MetaColumns + k + (clr ? 1 : 0);
                sheet.Resize(n, columns);
                ReoGridTableAppearance.ApplyCellDefaults(sheet);
                sheet.SetSettings(WorksheetSettings.View_ShowColumnHeader, true);
                for (int c = 0; c < columns; c++)
                    ReoGridTableAppearance.SetColumnHeader(grid, c, kind: c >= MetaColumns ? ReoGridColumnKind.Output : ReoGridColumnKind.Input);
                ReoGridTableAppearance.ConfigureColumnHeaderHeight(sheet);

                sheet.ColumnHeaders[0].Text = GeoText.T("table_col_category", "Group");
                sheet.ColumnHeaders[1].Text = GeoText.T("gchem_col_sample", "Sample");
                for (int j = 0; j < k; j++) sheet.ColumnHeaders[MetaColumns + j].Text = result.CoordinateNames[j];
                if (clr) sheet.ColumnHeaders[MetaColumns + k].Text = "Σ";

                sheet.SetColumnsWidth(0, 1, 100);
                sheet.SetColumnsWidth(1, 1, 100);
                for (int j = 0; j < k + (clr ? 1 : 0); j++)
                    sheet.SetColumnsWidth(MetaColumns + j, 1, ReoGridTableAppearance.GetHeaderColumnWidth(sheet.ColumnHeaders[MetaColumns + j].Text, 76, 200));

                for (int i = 0; i < n; i++)
                {
                    int source = result.Prepared.Rows[i];
                    int g = table.GroupIndex[source];
                    sheet[i, 0] = g >= 0 && g < table.Groups.Count ? table.Groups[g].Name : string.Empty;
                    sheet[i, 1] = table.SampleNames[source];
                    double sum = 0;
                    for (int j = 0; j < k; j++)
                    {
                        double v = result.Y[i * k + j];
                        sum += v;
                        sheet[i, MetaColumns + j] = v.ToString("0.000", CultureInfo.InvariantCulture);
                    }
                    if (clr) sheet[i, MetaColumns + k] = sum.ToString("0.000", CultureInfo.InvariantCulture);
                }

                sheet.SetRangeStyles(new RangePosition(0, MetaColumns, n, k + (clr ? 1 : 0)), new WorksheetRangeStyle
                {
                    Flag = PlainStyleFlag.HorizontalAlign,
                    HAlign = ReoGridHorAlign.Right,
                });
                ReoGridTableAppearance.ApplyBodyRowHeight(sheet, 0, n);
                ReoGridTableAppearance.StyleRowHeaders(grid);
                sheet.FreezeToCell(0, MetaColumns);   // 冻结分类 + 样品两列
            }
            finally
            {
                sheet.SetSettings(WorksheetSettings.Edit_Readonly, true);
            }
        }
    }
}
