using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using unvell.ReoGrid;
using unvell.ReoGrid.Events;
using unvell.ReoGrid.Graphics;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>
    /// 输入表（分类 / 样品 / 各成分）的 ReoGrid 工作表：设置列头、粘贴时自动扩行、行头状态点，
    /// 并在单元格变化后（防抖）把表格内容读成 <see cref="CompositionTable"/>。
    /// </summary>
    public sealed class ClosureSheetController : IWorksheetColumnHeaderProvider, IWorksheetRowStatusProvider
    {
        private const int InitialRows = 300;
        private const int MetaColumns = 2;

        private readonly ReoGridControl _grid;
        private readonly CompositionKind _kind;
        private readonly CompositionSchema _schema;
        private readonly Func<long> _nextVersion;
        private readonly Action<ClosureReadResult> _onRead;
        private readonly DispatcherTimer _debounce;
        private bool _suppress;
        private bool[] _visible;
        private int[] _activeParts = [];
        private CompositionSchema _activeSchema;

        public event EventHandler? ColumnHeaderInfoChanged;
        public event EventHandler? RowStatusChanged;

        public ClosureSheetController(ReoGridControl grid, CompositionKind kind, Func<long> nextVersion, Action<ClosureReadResult> onRead)
        {
            _grid = grid;
            _kind = kind;
            _schema = CompositionSchema.Get(kind);
            _visible = Enumerable.Repeat(true, _schema.PartCount).ToArray();
            _activeSchema = _schema;
            _activeParts = Enumerable.Range(0, _schema.PartCount).ToArray();
            _nextVersion = nextVersion;
            _onRead = onRead;
            _debounce = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
            _debounce.Tick += (_, _) =>
            {
                _debounce.Stop();
                ReadSheet();
            };

            Initialize();
            LanguageService.Instance.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != "Item[]") return;
                RefreshHeaders();
                ColumnHeaderInfoChanged?.Invoke(this, EventArgs.Empty);
            };
        }

        private Worksheet Sheet => _grid.CurrentWorksheet;

        private void Initialize()
        {
            ReoGridImeHelper.Attach(_grid);
            _grid.SetSettings(WorkbookSettings.View_ShowSheetTabControl, false);

            var sheet = Sheet;
            int columns = MetaColumns + _schema.PartCount;
            sheet.Resize(InitialRows, columns);
            ReoGridTableAppearance.ApplyCellDefaults(sheet);
            sheet.SetSettings(WorksheetSettings.View_ShowColumnHeader, true);
            for (int c = 0; c < columns; c++) ReoGridTableAppearance.SetColumnHeader(_grid, c);
            ReoGridTableAppearance.ConfigureColumnHeaderHeight(sheet);

            sheet.SetRangeStyles(new RangePosition(0, MetaColumns, InitialRows, _schema.PartCount), new WorksheetRangeStyle
            {
                Flag = PlainStyleFlag.HorizontalAlign,
                HAlign = ReoGridHorAlign.Right,
            });
            sheet.SetColumnsWidth(0, 1, 100);
            sheet.SetColumnsWidth(1, 1, 100);
            sheet.SetColumnsWidth(MetaColumns, _schema.PartCount, 76);
            sheet.FreezeToCell(0, MetaColumns);   // 冻结分类 + 样品两列
            RefreshHeaders();

            ReoGridTableAppearance.SetColumnHeaderProvider(_grid, this);
            ReoGridTableAppearance.SetRowStatusProvider(_grid, this);

            sheet.CellDataChanged += OnCellDataChanged;
            sheet.RangeDataChanged += OnRangeDataChanged;
            sheet.BeforePaste += OnBeforePaste;
        }

        /// <summary>
        /// “选择元素”：只显示（并读取）指定序号的成分列，其余列隐藏但数据保留；<paramref name="read"/> 为 true 时立即重读一次表格。
        /// </summary>
        public void SetVisibleParts(IReadOnlyList<int> parts, bool read = true)
        {
            var mask = new bool[_schema.PartCount];
            foreach (int p in parts)
                if (p >= 0 && p < mask.Length) mask[p] = true;
            _visible = mask;
            _activeParts = Enumerable.Range(0, mask.Length).Where(j => mask[j]).ToArray();
            _activeSchema = _activeParts.Length == mask.Length ? _schema : _schema.Subset(_activeParts);

            var sheet = Sheet;
            for (int j = 0; j < mask.Length; j++)
            {
                if (mask[j]) sheet.ShowColumns(MetaColumns + j, 1);
                else sheet.HideColumns(MetaColumns + j, 1);
            }
            sheet.RequestInvalidate();
            ColumnHeaderInfoChanged?.Invoke(this, EventArgs.Empty);
            RowStatusChanged?.Invoke(this, EventArgs.Empty);
            if (read) ReadSheet();
        }

        private void RefreshHeaders()
        {
            var sheet = Sheet;
            sheet.ColumnHeaders[0].Text = GeoText.T("table_col_category", "Group");
            sheet.ColumnHeaders[1].Text = GeoText.T("gchem_col_sample", "Sample");
            for (int j = 0; j < _schema.PartCount; j++) sheet.ColumnHeaders[MetaColumns + j].Text = _schema.Parts[j].Symbol;
            sheet.RequestInvalidate();
        }

        // ------------------------------------------------------------------ 列头 / 行头

        public string? GetGroup(int column) => column < MetaColumns ? null : GeoText.T(
            _kind == CompositionKind.Major ? "gchem_kind_major" : "gchem_kind_trace",
            _kind == CompositionKind.Major ? "Major elements" : "Trace elements");

        public string? GetUnit(int column) => column < MetaColumns ? null : _schema.Unit;

        public WorksheetRowStatus GetRowStatus(int row)
        {
            var sheet = Sheet;
            if (row < 0 || row >= sheet.RowCount) return WorksheetRowStatus.None;
            bool any = false, numeric = false, textual = false, blank = false;
            foreach (int j in _activeParts)
            {
                string text = CellText(sheet, row, MetaColumns + j);
                if (text.Length == 0) { blank = true; continue; }
                any = true;
                if (IsBelowDetection(text)) { blank = true; continue; }
                if (TryNumber(text, out double value))
                {
                    numeric = true;
                    if (value <= 0) blank = true;
                }
                else textual = true;
            }
            if (!any && !blank) return WorksheetRowStatus.None;
            if (!any && CellText(sheet, row, 0).Length == 0 && CellText(sheet, row, 1).Length == 0) return WorksheetRowStatus.None;
            if (textual) return numeric ? WorksheetRowStatus.Error : WorksheetRowStatus.None;   // 全是文字的行视为表头
            return blank ? WorksheetRowStatus.Warning : WorksheetRowStatus.Ok;
        }

        private static string CellText(Worksheet sheet, int row, int col) => (InvariantNumberParser.ToText(sheet.GetCellData(row, col)) ?? string.Empty).Trim();

        private static bool IsBelowDetection(string text) =>
            text.StartsWith('<') || text.StartsWith("nd", StringComparison.OrdinalIgnoreCase) || text.StartsWith("n.d", StringComparison.OrdinalIgnoreCase) || text.StartsWith("bdl", StringComparison.OrdinalIgnoreCase);

        private static bool TryNumber(string text, out double value) =>
            double.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

        // ------------------------------------------------------------------ 编辑与读取

        private void OnBeforePaste(object? sender, BeforeRangeOperationEventArgs e)
        {
            if (!Clipboard.ContainsText()) return;
            string text = Clipboard.GetText();
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Split(["\r\n", "\r", "\n"], StringSplitOptions.None);
            int count = lines.Length;
            if (lines[^1].Length == 0) count--;
            int required = Sheet.SelectionRange.Row + count;
            if (required > Sheet.RowCount) Sheet.RowCount = required;
        }

        private void OnCellDataChanged(object? sender, CellEventArgs e)
        {
            if (_suppress) return;
            if (e.Cell.Row >= Sheet.RowCount - 1) Sheet.RowCount += 20;
            QueueRead();
        }

        private void OnRangeDataChanged(object? sender, RangeEventArgs e)
        {
            if (_suppress) return;
            QueueRead();
        }

        private void QueueRead()
        {
            _debounce.Stop();
            _debounce.Start();
            RowStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>把工作表内容读成成分表并通知 ViewModel；</summary>
        public void ReadSheet()
        {
            var sheet = Sheet;
            // 只读取当前勾选的成分列（样品、分组列始终读取）。
            var sourceColumns = Enumerable.Range(0, MetaColumns).Concat(_activeParts.Select(j => MetaColumns + j)).ToArray();
            int columns = sourceColumns.Length;
            int last = -1;
            for (int r = sheet.RowCount - 1; r >= 0 && last < 0; r--)
                for (int c = 0; c < columns; c++)
                    if (CellText(sheet, r, sourceColumns[c]).Length > 0) { last = r; break; }

            var rows = new List<string[]>();
            for (int r = 0; r <= last; r++)
            {
                var cells = new string[columns];
                for (int c = 0; c < columns; c++) cells[c] = CellText(sheet, r, sourceColumns[c]);
                rows.Add(cells);
            }

            var result = ClosureTableReader.Read(rows, 1, _activeSchema, GeoText.T("gchem_ungrouped", "Ungrouped"), _nextVersion());
            RowStatusChanged?.Invoke(this, EventArgs.Empty);
            _onRead(result);
        }

        /// <summary>把成分表写入工作表（示例）；之后不再触发读取。</summary>
        public void Write(CompositionTable table)
        {
            var sheet = Sheet;
            _suppress = true;
            try
            {
                Clear(resetSize: false);
                int columns = MetaColumns + _schema.PartCount;
                if (sheet.RowCount < table.Count + 20) sheet.RowCount = table.Count + 20;
                for (int i = 0; i < table.Count; i++)
                {
                    sheet[i, 0] = GroupName(table, i);
                    sheet[i, 1] = table.SampleNames[i];
                    for (int j = 0; j < _schema.PartCount; j++)
                    {
                        double v = table[i, j];
                        sheet[i, MetaColumns + j] = v;
                    }
                }
                ReoGridTableAppearance.ApplyBodyRowHeight(sheet, 0, sheet.RowCount);
                ReoGridTableAppearance.StyleRowHeaders(_grid);
            }
            finally { _suppress = false; }
            RowStatusChanged?.Invoke(this, EventArgs.Empty);
        }

        private static string GroupName(CompositionTable table, int row) =>
            table.GroupIndex[row] >= 0 && table.GroupIndex[row] < table.Groups.Count ? table.Groups[table.GroupIndex[row]].Name : string.Empty;

        /// <summary>清空单元格并通知计算侧重新读取。</summary>
        public void ClearData()
        {
            Clear();
            ReadSheet();
        }

        /// <summary>清空工作表内容与底色。</summary>
        public void Clear(bool resetSize = true)
        {
            var sheet = Sheet;
            bool previous = _suppress;
            _suppress = true;
            try
            {
                sheet.ClearRangeContent(RangePosition.EntireRange, CellElementFlag.Data);
                if (resetSize && sheet.RowCount > InitialRows) sheet.RowCount = InitialRows;
            }
            finally { _suppress = previous; }
            RowStatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
