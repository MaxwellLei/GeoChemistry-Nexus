using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Services;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.MineralNormalization;
using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace GeoChemistryNexus.ViewModels.MineralNormalization
{
    /// <summary>标准矿物计算类型</summary>
    public enum MineralNormalizationType { Cipw, Niggli }

    /// <summary>左侧列表中的一个选项。名称与说明随语言切换刷新。</summary>
    public sealed partial class MineralNormalizationToolItem : ObservableObject
    {
        private readonly string _nameKey;
        private readonly string _nameFallback;
        private readonly string _docKey;
        private readonly string _docFallback;

        public MineralNormalizationToolItem(
            MineralNormalizationType type,
            string shortName,
            string subtitle,
            string nameKey,
            string nameFallback,
            string docKey,
            string docFallback)
        {
            Type = type;
            ShortName = shortName;
            Subtitle = subtitle;
            _nameKey = nameKey;
            _nameFallback = nameFallback;
            _docKey = docKey;
            _docFallback = docFallback;
        }

        public MineralNormalizationType Type { get; }
        public string ShortName { get; }
        /// <summary>作者 + 年份，例如 "Cross et al. · 1902"。</summary>
        public string Subtitle { get; }
        public string Name => LanguageService.GetString(_nameKey, _nameFallback);
        public string Description => LanguageService.GetString(_docKey, _docFallback);

        [ObservableProperty]
        private bool _isSelected;

        public void Refresh() => OnPropertyChanged(string.Empty);
    }

    /// <summary>左侧列表中的一个分组（如 CIPW、Niggli）。</summary>
    public sealed class MineralNormalizationGroupItem
    {
        public MineralNormalizationGroupItem(string title, IReadOnlyList<MineralNormalizationToolItem> tools)
        {
            Title = title;
            Tools = tools;
        }

        public string Title { get; }
        public IReadOnlyList<MineralNormalizationToolItem> Tools { get; }
    }

    /// <summary>
    /// “标准矿物计算”容器页：左侧按分组选择，右侧显示说明，点击【进入计算】切换到对应计算页面。
    /// </summary>
    public sealed partial class MineralNormalizationPageViewModel : ObservableObject
    {
        private readonly List<MineralNormalizationToolItem> _items;

        public MineralNormalizationPageViewModel()
        {
            var cipw = new MineralNormalizationToolItem(
                MineralNormalizationType.Cipw,
                "CIPW",
                "Cross et al. · 1902",
                "cipw_norm", "CIPW 标准矿物计算",
                "cipw_doc_description", "CIPW standard mineral calculation (Cross et al., 1902).");

            var niggli = new MineralNormalizationToolItem(
                MineralNormalizationType.Niggli,
                "Niggli",
                "Barth & Niggli · 1948",
                "niggli_norm", "Niggli 标准矿物计算",
                "niggli_doc_description", "Barth–Niggli molecular norm (Catanorm) and Niggli values.");

            _items = [cipw, niggli];

            Groups =
            [
                new MineralNormalizationGroupItem("CIPW", [cipw]),
                new MineralNormalizationGroupItem("Niggli", [niggli]),
            ];

            SelectTool(cipw);
            LanguageService.Instance.PropertyChanged += OnLanguageChanged;
        }

        public IReadOnlyList<MineralNormalizationGroupItem> Groups { get; }

        /// <summary>用户请求进入计算页面（由 View 响应并完成导航）。</summary>
        public event Action<MineralNormalizationType>? EnterCalculationRequested;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CurrentDocument))]
        private MineralNormalizationToolItem? _selectedTool;

        public string ModuleTitle => LanguageService.GetString("min_norm_module_title", "Normative mineral calculation");

        public ToolDocument CurrentDocument => SelectedTool?.Type == MineralNormalizationType.Niggli
            ? MineralNormDocuments.Niggli()
            : MineralNormDocuments.Cipw();

        [RelayCommand]
        private void SelectTool(MineralNormalizationToolItem? item)
        {
            if (item == null) return;
            foreach (var tool in _items)
            {
                tool.IsSelected = ReferenceEquals(tool, item);
            }
            SelectedTool = item;
        }

        [RelayCommand]
        private void EnterCalculation()
        {
            if (SelectedTool == null) return;
            EnterCalculationRequested?.Invoke(SelectedTool.Type);
        }

        private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "Item[]") return;
            foreach (var item in _items) item.Refresh();
            OnPropertyChanged(nameof(ModuleTitle));
            OnPropertyChanged(nameof(CurrentDocument));
        }
    }
}
