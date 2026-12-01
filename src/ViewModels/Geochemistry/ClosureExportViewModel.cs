using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services.Geochemistry;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace GeoChemistryNexus.ViewModels.Geochemistry
{
    /// <summary>导出窗口的状态：待导出 / 正在写出 / 已导出。</summary>
    public enum ClosureExportState
    {
        Idle,
        Busy,
        Done,
    }

    /// <summary>“将生成的文件”预览里的一行：前缀部分高亮，后缀部分普通显示。</summary>
    public sealed class ClosureExportFileRow
    {
        public ClosureExportFileRow(string prefix, string suffix, string format)
        {
            Prefix = string.IsNullOrWhiteSpace(prefix) ? "…" : prefix.Trim();
            Suffix = suffix;
            Format = format.ToLowerInvariant();
            IconData = Format switch
            {
                "svg" => "M3.5,3 H12.5 A1.5,1.5 0 0 1 14,4.5 V11.5 A1.5,1.5 0 0 1 12.5,13 H3.5 A1.5,1.5 0 0 1 2,11.5 V4.5 A1.5,1.5 0 0 1 3.5,3 Z M5.6,6.3 L4,8 L5.6,9.7 M10.4,6.3 L12,8 L10.4,9.7 M8.9,5.8 L7.1,10.2",
                "png" => "M3.5,3 H12.5 A1.5,1.5 0 0 1 14,4.5 V11.5 A1.5,1.5 0 0 1 12.5,13 H3.5 A1.5,1.5 0 0 1 2,11.5 V4.5 A1.5,1.5 0 0 1 3.5,3 Z M6.6,6.4 A1,1 0 1 1 4.6,6.4 A1,1 0 1 1 6.6,6.4 M2.5,12 L6.1,8.6 L8.7,10.9 L10.7,9.1 L14,12",
                "json" => "M6,2.8 C4.6,2.8 4.5,3.8 4.5,4.8 C4.5,5.8 4.5,6.8 3,8 C4.5,9.2 4.5,10.2 4.5,11.2 C4.5,12.2 4.6,13.2 6,13.2 M10,2.8 C11.4,2.8 11.5,3.8 11.5,4.8 C11.5,5.8 11.5,6.8 13,8 C11.5,9.2 11.5,10.2 11.5,11.2 C11.5,12.2 11.4,13.2 10,13.2",
                _ => "M3.5,3 H12.5 A1.5,1.5 0 0 1 14,4.5 V11.5 A1.5,1.5 0 0 1 12.5,13 H3.5 A1.5,1.5 0 0 1 2,11.5 V4.5 A1.5,1.5 0 0 1 3.5,3 Z M2,6.4 H14 M2,9.7 H14 M6.5,3 V13",
            };
        }

        public string Prefix { get; }
        public string Suffix { get; }
        public string Format { get; }
        public string IconData { get; }
        public string FullName => Prefix + Suffix;
    }

    /// <summary>
    /// 导出结果窗口的 ViewModel：勾选导出内容、保存位置、文件名前缀、文件预览与校验。
    /// 实际写文件由 <see cref="ClosureWorkbenchViewModel.ExportAsync"/> 完成。
    /// </summary>
    public sealed partial class ClosureExportViewModel : ObservableObject
    {
        private static string _lastFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        private readonly ClosureWorkbenchViewModel _workbench;
        private int _exportedCount;

        public ClosureExportViewModel(ClosureWorkbenchViewModel workbench)
        {
            _workbench = workbench;
            Title = GeoText.F("gchem_exp_title", "Export {0} results", workbench.ToolShort);
            Items = workbench.CreateExportItems();
            foreach (var item in Items)
                item.PropertyChanged += OnItemChanged;

            _folder = _lastFolder;
            _prefix = workbench.DefaultExportPrefix;
            RebuildFiles();
        }

        public string Title { get; }

        /// <summary>可导出的内容（勾选状态由列表里的复选框直接修改）。</summary>
        public IReadOnlyList<ClosureExportItem> Items { get; }

        /// <summary>请求关闭窗口。</summary>
        public event Action? CloseRequested;

        /// <summary>由窗口提供的选择文件夹对话框：参数为初始目录，返回所选目录（取消返回 null）。</summary>
        public Func<string, string?>? BrowseFolder { get; set; }

        [ObservableProperty]
        private string _folder;

        [ObservableProperty]
        private string _prefix;

        [ObservableProperty]
        private IReadOnlyList<ClosureExportFileRow> _files = [];

        [ObservableProperty]
        private string _errorMessage = string.Empty;

        [ObservableProperty]
        private bool _folderInvalid;

        [ObservableProperty]
        private bool _prefixInvalid;

        [ObservableProperty]
        private ClosureExportState _state = ClosureExportState.Idle;

        public bool HasError => ErrorMessage.Length > 0;
        public bool IsBusy => State == ClosureExportState.Busy;
        public bool IsDone => State == ClosureExportState.Done;
        public bool IsIdle => State == ClosureExportState.Idle;
        public bool HasFiles => Files.Count > 0;
        public int SelectedCount => Items.Count(i => i.IsSelected);
        public string FileCountText => GeoText.F("gchem_exp_count", "{0}", Files.Count);

        public string ToggleAllText => SelectedCount == Items.Count
            ? GeoText.T("gchem_exp_select_none", "Clear all")
            : GeoText.T("gchem_exp_select_all", "Select all");

        public string StatusText => State switch
        {
            ClosureExportState.Busy => GeoText.T("gchem_exp_status_busy", "Writing files…"),
            ClosureExportState.Done => GeoText.F("gchem_exp_status_done", "Exported {0} files", _exportedCount),
            _ => GeoText.F("gchem_exp_status_idle", "{0} files will be exported", SelectedCount),
        };

        public string ExportText => IsBusy
            ? GeoText.T("gchem_exp_busy_btn", "Exporting…")
            : GeoText.T("gchem_btn_export", "Export");

        partial void OnFolderChanged(string value) => OnInputsChanged();

        partial void OnPrefixChanged(string value) => OnInputsChanged();

        partial void OnStateChanged(ClosureExportState value) => OnPropertyChanged(string.Empty);

        private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ClosureExportItem.IsSelected)) OnInputsChanged();
        }

        /// <summary>任何输入变化：清除校验提示，已导出状态回到待导出，并刷新文件预览。</summary>
        private void OnInputsChanged()
        {
            ErrorMessage = string.Empty;
            FolderInvalid = false;
            PrefixInvalid = false;
            if (State != ClosureExportState.Busy) State = ClosureExportState.Idle;
            RebuildFiles();
            OnPropertyChanged(string.Empty);
        }

        private void RebuildFiles()
            => Files = Items.Where(i => i.IsSelected)
                .SelectMany(i => i.Outputs)
                .Select(o => new ClosureExportFileRow(Prefix, _workbench.ExportFileSuffix(o.Key), o.Format))
                .ToList();

        [RelayCommand]
        private void ToggleAll()
        {
            bool all = SelectedCount != Items.Count;
            foreach (var item in Items) item.IsSelected = all;
        }

        [RelayCommand]
        private void Browse()
        {
            string? picked = BrowseFolder?.Invoke(Folder);
            if (!string.IsNullOrWhiteSpace(picked)) Folder = picked;
        }

        [RelayCommand]
        private void OpenFolder() => FileHelper.RevealInExplorer(Folder.Trim());

        [RelayCommand]
        private void Cancel() => CloseRequested?.Invoke();

        [RelayCommand]
        private async Task ExportAsync()
        {
            if (IsBusy) return;

            string folder = Folder.Trim();
            string prefix = Prefix.Trim();
            var keys = Items.Where(i => i.IsSelected).SelectMany(i => i.Outputs).Select(o => o.Key).ToList();

            string? error = null;
            bool folderBad = false, prefixBad = false;
            if (keys.Count == 0)
            {
                error = GeoText.T("gchem_exp_err_none", "Select at least one item to export.");
            }
            else if (folder.Length == 0)
            {
                error = GeoText.T("gchem_exp_err_folder", "Choose a folder to save to.");
                folderBad = true;
            }
            else if (prefix.Length == 0 || prefix.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            {
                error = GeoText.T("gchem_exp_err_prefix", "The file name prefix is empty or contains invalid characters.");
                prefixBad = true;
            }

            if (error != null)
            {
                ErrorMessage = error;
                FolderInvalid = folderBad;
                PrefixInvalid = prefixBad;
                OnPropertyChanged(string.Empty);
                return;
            }

            ErrorMessage = string.Empty;
            FolderInvalid = false;
            PrefixInvalid = false;
            State = ClosureExportState.Busy;
            try
            {
                var written = await _workbench.ExportAsync(keys, folder, prefix);
                _lastFolder = folder;
                _exportedCount = written.Count;
                State = ClosureExportState.Done;
            }
            catch (Exception ex)
            {
                State = ClosureExportState.Idle;
                ErrorMessage = ex.Message;
                OnPropertyChanged(string.Empty);
            }
        }
    }
}
