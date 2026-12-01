using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Services;
using GeoChemistryNexus.Services.Geochemistry;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace GeoChemistryNexus.ViewModels.Geochemistry
{
    /// <summary>工具列表中的一项。</summary>
    public sealed partial class GeochemistryToolItem : ObservableObject
    {
        public GeochemistryToolItem(GeochemistryToolInfo info) => Info = info;

        public GeochemistryToolInfo Info { get; }
        public GeochemistryTool Tool => Info.Tool;
        public string Short => Info.Short;
        public string Name => Info.Name;
        public string Subtitle => Info.Subtitle;
        public bool IsAvailable => Info.IsAvailable;

        [ObservableProperty]
        private bool _isSelected;

        public void Refresh() => OnPropertyChanged(string.Empty);
    }

    /// <summary>工具列表中的一个分组。</summary>
    public sealed class GeochemistryToolGroupItem : ObservableObject
    {
        public void Refresh() => OnPropertyChanged(string.Empty);

        public GeochemistryToolGroupItem(GeochemistryToolGroup group, IReadOnlyList<GeochemistryToolItem> tools)
        {
            Group = group;
            Tools = tools;
        }

        public GeochemistryToolGroup Group { get; }
        public IReadOnlyList<GeochemistryToolItem> Tools { get; }
        public string Title => GeochemistryCatalog.GroupTitle(Group);
    }

    /// <summary>
    /// “地球化学”页：浏览模式（工具列表 + 说明文档）与工作台模式（闭合效应校正向导）。
    /// 分形工具暂未实现，只在列表里占位。
    /// </summary>
    public sealed partial class GeochemistryPageViewModel : ObservableObject
    {
        private readonly List<GeochemistryToolItem> _items;

        public GeochemistryPageViewModel()
        {
            _items = GeochemistryCatalog.All.Select(info => new GeochemistryToolItem(info)).ToList();
            Groups = _items.GroupBy(i => i.Info.Group)
                .Select(g => new GeochemistryToolGroupItem(g.Key, g.ToList()))
                .ToList();
            Workbench = new ClosureWorkbenchViewModel();
            Workbench.ExitRequested += (_, _) => CloseWorkbench();
            SelectTool(_items.First(i => i.IsAvailable));
            LanguageService.Instance.PropertyChanged += OnLanguageChanged;
        }

        public IReadOnlyList<GeochemistryToolGroupItem> Groups { get; }

        public ClosureWorkbenchViewModel Workbench { get; }

        [ObservableProperty]
        private GeochemistryToolItem? _selectedTool;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsBrowsing))]
        private bool _isWorkbenchOpen;

        public bool IsBrowsing => !IsWorkbenchOpen;

        public ToolDocument CurrentDocument => ClosureDocuments.Get(SelectedTool?.Tool ?? GeochemistryTool.Clr);

        public bool CanOpenWorkbench => SelectedTool is { IsAvailable: true, Info.ClosureTool: not null };

        public string ModuleTitle => GeoText.T("gchem_module_title", "Geochemistry");

        [RelayCommand]
        private void SelectTool(GeochemistryToolItem? item)
        {
            if (item == null) return;
            foreach (var other in _items) other.IsSelected = ReferenceEquals(other, item);
            SelectedTool = item;
            OnPropertyChanged(nameof(CurrentDocument));
            OnPropertyChanged(nameof(CanOpenWorkbench));
        }

        [RelayCommand]
        private void OpenWorkbench(GeochemistryToolItem? item)
        {
            item ??= SelectedTool;
            if (item == null) return;
            SelectTool(item);
            if (item.Info.ClosureTool is not { } tool || !item.IsAvailable) return;
            Workbench.Open(tool);
            IsWorkbenchOpen = true;
        }

        [RelayCommand]
        private void CloseWorkbench() => IsWorkbenchOpen = false;

        private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "Item[]") return;
            foreach (var item in _items) item.Refresh();
            foreach (var group in Groups) group.Refresh();
            OnPropertyChanged(nameof(CurrentDocument));
            OnPropertyChanged(nameof(ModuleTitle));
        }
    }
}
