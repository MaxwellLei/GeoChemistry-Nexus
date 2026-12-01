using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Services;
using unvell.ReoGrid;

namespace GeoChemistryNexus.Helpers
{
    /// <summary>
    /// 数据表格工具栏的共用操作：插入行、删除行、导出当前表格为 CSV、清空当前表格数据。
    /// 只作用于当前数据表格（不涉及图上数据点等其他状态），各模块 ViewModel 持有一个实例并把命令绑定到工具栏。
    /// </summary>
    public partial class ReoGridDataActions : ObservableObject
    {
        private const int MaxInsertRowCount = 500;

        private readonly Func<ReoGridControl?> _gridProvider;
        private readonly Action? _beforeClear;
        private readonly Action? _afterClear;
        private readonly Func<Task>? _exportOverride;
        private readonly Func<Task>? _clearOverride;
        private readonly bool _includeColumnHeaders;

        [ObservableProperty]
        private bool _isInsertRowMenuOpen;

        [ObservableProperty]
        private int _insertRowsAboveCount = 1;

        [ObservableProperty]
        private int _insertRowsBelowCount = 1;

        [ObservableProperty]
        private string _deleteRowButtonText = string.Empty;

        [ObservableProperty]
        private string _insertRowHintText = string.Empty;

        /// <param name="gridProvider">返回当前要操作的 ReoGrid 控件（可能为 null）。</param>
        /// <param name="beforeClear">清空表格前的模块额外处理（如图解清除图上数据点）。</param>
        /// <param name="afterClear">清空表格后的模块额外处理（如重建表头）。</param>
        /// <param name="exportOverride">模块自定义导出（替代通用 CSV 导出），例如 CIPW 的专用导出。</param>
        /// <param name="clearOverride">模块自定义清空（替代通用清空），需自行完成确认与清空。</param>
        /// <param name="includeColumnHeaders">导出时是否先写一行原生列头。图解模块的列头已在单元格里，传 false。</param>
        public ReoGridDataActions(Func<ReoGridControl?> gridProvider, Action? beforeClear = null, Action? afterClear = null,
            Func<Task>? exportOverride = null, Func<Task>? clearOverride = null, bool includeColumnHeaders = true)
        {
            _gridProvider = gridProvider;
            _beforeClear = beforeClear;
            _afterClear = afterClear;
            _exportOverride = exportOverride;
            _clearOverride = clearOverride;
            _includeColumnHeaders = includeColumnHeaders;
            _deleteRowButtonText = LanguageService.GetString("data_toolbar_delete_row", "Delete row");
        }

        partial void OnIsInsertRowMenuOpenChanged(bool value)
        {
            if (value) UpdateSelectedRowToolbarText();
        }

        private Worksheet? CurrentSheet => _gridProvider()?.CurrentWorksheet;

        /// <summary>在选中行上方插入行。</summary>
        [RelayCommand]
        private void AddRowUp()
        {
            var worksheet = CurrentSheet;
            if (worksheet == null) return;

            int count = Math.Clamp(InsertRowsAboveCount, 1, MaxInsertRowCount);
            InsertRowsAboveCount = count;
            IsInsertRowMenuOpen = false;

            worksheet.InsertRows(worksheet.SelectionRange.Row, count);
            UpdateSelectedRowToolbarText();
        }

        /// <summary>在选中行下方插入行。</summary>
        [RelayCommand]
        private void AddRowDown()
        {
            var worksheet = CurrentSheet;
            if (worksheet == null) return;

            int count = Math.Clamp(InsertRowsBelowCount, 1, MaxInsertRowCount);
            InsertRowsBelowCount = count;
            IsInsertRowMenuOpen = false;

            var selection = worksheet.SelectionRange;
            worksheet.InsertRows(selection.Row + selection.Rows, count);
            UpdateSelectedRowToolbarText();
        }

        /// <summary>删除选中行（二次确认）。</summary>
        [RelayCommand]
        private async Task DeleteRow()
        {
            var worksheet = CurrentSheet;
            if (worksheet == null) return;

            if (!await MessageHelper.ShowAsyncDialog(LanguageService.Instance["confirm_delete_row"], LanguageService.Instance["Cancel"], LanguageService.Instance["Confirm"]))
            {
                return;
            }

            var selection = worksheet.SelectionRange;
            try
            {
                // ReoGrid 不允许行数为 0：选中全部行时保留一行
                if (selection.Rows >= worksheet.RowCount)
                {
                    if (worksheet.RowCount > 1)
                    {
                        worksheet.DeleteRows(selection.Row, worksheet.RowCount - 1);
                    }
                    return;
                }

                worksheet.DeleteRows(selection.Row, selection.Rows);
                UpdateSelectedRowToolbarText();
            }
            catch (Exception ex)
            {
                MessageHelper.Warning(LanguageService.Instance["failed_to_delete_row"] + ex.Message);
            }
        }

        /// <summary>导出当前数据表格为 CSV。</summary>
        [RelayCommand]
        private async Task ExportData()
        {
            if (_exportOverride != null)
            {
                await _exportOverride();
                return;
            }

            var worksheet = CurrentSheet;
            if (worksheet == null) return;

            string? filePath = await FileHelper.GetSaveFilePath2Async(
                title: LanguageService.Instance["save_as_csv_file"],
                filter: FileDialogFilterHelper.CsvFiles,
                defaultExt: ".csv",
                defaultFileName: worksheet.Name);
            if (string.IsNullOrEmpty(filePath)) return;

            try
            {
                var range = worksheet.UsedRange;
                var csvBuilder = new StringBuilder();
                var rows = new List<string>();

                if (_includeColumnHeaders)
                {
                    var headers = new List<string>();
                    bool any = false;
                    for (int c = range.Col; c <= range.EndCol; c++)
                    {
                        string header = c >= 0 && c < worksheet.ColumnCount ? worksheet.ColumnHeaders[c].Text ?? string.Empty : string.Empty;
                        if (header.Length > 0) any = true;
                        headers.Add(ReoGridFormatHelper.EscapeCsvCell(header));
                    }
                    if (any) rows.Add(string.Join(",", headers));
                }

                for (int r = range.Row; r <= range.EndRow; r++)
                {
                    var rowValues = new List<string>();
                    for (int c = range.Col; c <= range.EndCol; c++)
                    {
                        rowValues.Add(ReoGridFormatHelper.EscapeCsvCell(worksheet.GetCellText(r, c) ?? string.Empty));
                    }
                    rows.Add(string.Join(",", rowValues));
                }

                foreach (var line in rows) csvBuilder.AppendLine(line);
                await File.WriteAllTextAsync(filePath, csvBuilder.ToString(), new UTF8Encoding(true));

                MessageHelper.ExportSuccess(LanguageService.Instance["export_successful"], filePath);
            }
            catch (Exception ex)
            {
                MessageHelper.Error(LanguageService.Instance["export_failed"] + ex.Message);
            }
        }

        /// <summary>清空当前数据表格中的所有数据（二次确认）。</summary>
        [RelayCommand]
        private async Task ClearData()
        {
            if (_clearOverride != null)
            {
                await _clearOverride();
                return;
            }

            var worksheet = CurrentSheet;
            if (worksheet == null) return;

            if (!await MessageHelper.ShowAsyncDialog(LanguageService.Instance["confirm_clear_all_data"], LanguageService.Instance["Cancel"], LanguageService.Instance["Confirm"]))
            {
                return;
            }

            _beforeClear?.Invoke();
            worksheet.Reset();
            _afterClear?.Invoke();
            MessageHelper.Success(LanguageService.Instance["all_data_cleared"]);
        }

        /// <summary>根据当前选区刷新“删除行”按钮文字与“插入行”面板的基准行提示。</summary>
        public void UpdateSelectedRowToolbarText()
        {
            var worksheet = CurrentSheet;
            if (worksheet == null)
            {
                DeleteRowButtonText = LanguageService.GetString("data_toolbar_delete_row", "Delete row");
                InsertRowHintText = string.Empty;
                return;
            }

            var selection = worksheet.SelectionRange;
            int rowCount = Math.Max(1, selection.Rows);
            int firstRow = selection.Row + 1;
            var culture = CultureInfo.CurrentCulture;

            if (rowCount > 1)
            {
                DeleteRowButtonText = string.Format(culture,
                    LanguageService.GetString("data_toolbar_delete_n_rows", "Delete {0} rows"), rowCount);
                InsertRowHintText = string.Format(culture,
                    LanguageService.GetString("data_toolbar_insert_hint_range", "Based on rows {0}–{1}"), firstRow, firstRow + rowCount - 1);
            }
            else
            {
                DeleteRowButtonText = LanguageService.GetString("data_toolbar_delete_row", "Delete row");
                InsertRowHintText = string.Format(culture,
                    LanguageService.GetString("data_toolbar_insert_hint_single", "Based on row {0}"), firstRow);
            }
        }
    }
}
