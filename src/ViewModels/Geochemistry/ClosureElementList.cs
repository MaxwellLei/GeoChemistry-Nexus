using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.ViewModels.Geochemistry
{
    /// <summary>“选择元素”弹窗里的一个元素（对应输入表的一列）。</summary>
    public sealed partial class ClosureElementOption : ObservableObject
    {
        private readonly ClosureElementList _owner;

        public ClosureElementOption(ClosureElementList owner, int index, string name)
        {
            _owner = owner;
            Index = index;
            Name = name;
            _isSelected = true;
        }

        /// <summary>在 <see cref="CompositionSchema.Parts"/> 中的序号。</summary>
        public int Index { get; }
        public string Name { get; }

        [ObservableProperty]
        private bool _isSelected;

        /// <summary>是否符合搜索关键字。</summary>
        [ObservableProperty]
        private bool _isMatch = true;

        partial void OnIsSelectedChanged(bool value) => _owner.OnOptionToggled();

        /// <summary>双击：只保留这一个元素。</summary>
        [RelayCommand]
        private void Only() => _owner.SelectOnly(this);
    }

    /// <summary>弹窗里的一个分组（过渡金属、LILE、HFSE、稀土 …），带三态复选框。</summary>
    public sealed partial class ClosureElementGroup : ObservableObject
    {
        private readonly ClosureElementList _owner;
        private readonly string _titleKey;
        private readonly string _titleFallback;

        public ClosureElementGroup(ClosureElementList owner, string id, string titleKey, string titleFallback, string colorHex, IReadOnlyList<ClosureElementOption> items, bool showHeader)
        {
            _owner = owner;
            Id = id;
            _titleKey = titleKey;
            _titleFallback = titleFallback;
            ColorHex = colorHex;
            Items = items;
            ShowHeader = showHeader;
        }

        public string Id { get; }
        public string Title => GeoText.T(_titleKey, _titleFallback);
        public string ColorHex { get; }
        public IReadOnlyList<ClosureElementOption> Items { get; }
        /// <summary>只有一个分组（主量氧化物）时不显示组标题。</summary>
        public bool ShowHeader { get; }

        /// <summary>全选为 true，全不选为 false，部分选中为 null。</summary>
        public bool? IsChecked
        {
            get
            {
                int count = Items.Count(i => i.IsSelected);
                return count == 0 ? false : count == Items.Count ? true : null;
            }
        }

        public string CountText => $"{Items.Count(i => i.IsSelected)}/{Items.Count}";

        /// <summary>搜索时：组内有任何匹配项才显示该组。</summary>
        public bool IsVisible => Items.Any(i => i.IsMatch);

        [RelayCommand]
        private void Toggle() => _owner.SetGroup(this, IsChecked != true);

        internal void Refresh()
        {
            OnPropertyChanged(nameof(IsChecked));
            OnPropertyChanged(nameof(CountText));
            OnPropertyChanged(nameof(IsVisible));
        }

        internal void RefreshTitle() => OnPropertyChanged(nameof(Title));
    }

    /// <summary>
    /// 某一类（主量或微量）的元素勾选列表：分组、搜索、全选 / 反选 / 清空。
    /// 勾选结果通过 <see cref="Changed"/> 通知工作台，由它更新参与计算的成分与表格显示的列。
    /// </summary>
    public sealed partial class ClosureElementList : ObservableObject
    {
        private static readonly Dictionary<string, (string Key, string Fallback, string Color)> GroupInfo = new()
        {
            ["Major"] = ("gchem_grp_major", "Major oxides", "#3C4A98"),
            ["Tm"] = ("gchem_grp_tm", "Transition metals", "#E0892B"),
            ["Lile"] = ("gchem_grp_lile", "LILE", "#2A9D8F"),
            ["Hfse"] = ("gchem_grp_hfse", "HFSE", "#3C4A98"),
            ["Lree"] = ("gchem_grp_lree", "LREE", "#B2182B"),
            ["Mree"] = ("gchem_grp_mree", "MREE", "#7A5BD0"),
            ["Hree"] = ("gchem_grp_hree", "HREE", "#C2185B"),
            ["Other"] = ("gchem_grp_other", "Others", "#6B7280"),
        };

        private readonly CompositionSchema _schema;
        private readonly Action<ClosureElementList> _changed;
        private readonly List<ClosureElementOption> _options;
        private bool _bulk;

        public ClosureElementList(CompositionSchema schema, Action<ClosureElementList> changed)
        {
            _schema = schema;
            _changed = changed;
            _options = schema.Parts.Select((p, i) => new ClosureElementOption(this, i, p.Symbol)).ToList();

            var order = schema.GroupOrder;
            Groups = order
                .Select(id =>
                {
                    var items = _options.Where(o => schema.Parts[o.Index].Group == id).ToList();
                    var info = GroupInfo[id];
                    return new ClosureElementGroup(this, id, info.Key, info.Fallback, info.Color, items, order.Count > 1);
                })
                .Where(g => g.Items.Count > 0)
                .ToList();
        }

        public CompositionKind Kind => _schema.Kind;
        public IReadOnlyList<ClosureElementGroup> Groups { get; }

        public int TotalCount => _options.Count;
        public int SelectedCount => _options.Count(o => o.IsSelected);

        /// <summary>被勾选元素在 <see cref="CompositionSchema.Parts"/> 中的序号（保持原顺序）。</summary>
        public IReadOnlyList<int> SelectedParts => _options.Where(o => o.IsSelected).Select(o => o.Index).ToList();

        /// <summary>全选为 true，全不选为 false，部分选中为 null。</summary>
        public bool? AllChecked
        {
            get
            {
                int count = SelectedCount;
                return count == 0 ? false : count == TotalCount ? true : null;
            }
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(NoResult))]
        private string _searchText = string.Empty;

        public bool NoResult => Groups.All(g => !g.IsVisible);

        partial void OnSearchTextChanged(string value)
        {
            string query = (value ?? string.Empty).Trim();
            foreach (var option in _options)
                option.IsMatch = query.Length == 0 || option.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            foreach (var group in Groups) group.Refresh();
            OnPropertyChanged(nameof(NoResult));
        }

        [RelayCommand]
        private void ToggleAll() => Apply(() =>
        {
            bool select = AllChecked != true;
            foreach (var option in _options) option.IsSelected = select;
        });

        [RelayCommand]
        private void Invert() => Apply(() =>
        {
            foreach (var option in _options) option.IsSelected = !option.IsSelected;
        });

        [RelayCommand]
        private void Clear() => Apply(() =>
        {
            foreach (var option in _options) option.IsSelected = false;
        });

        internal void SetGroup(ClosureElementGroup group, bool select) => Apply(() =>
        {
            foreach (var option in group.Items) option.IsSelected = select;
        });

        internal void SelectOnly(ClosureElementOption only) => Apply(() =>
        {
            foreach (var option in _options) option.IsSelected = ReferenceEquals(option, only);
        });

        internal void OnOptionToggled()
        {
            if (_bulk) return;
            Raise();
        }

        /// <summary>批量修改勾选：期间不逐项通知，结束后只通知一次。</summary>
        private void Apply(Action change)
        {
            _bulk = true;
            try { change(); }
            finally { _bulk = false; }
            Raise();
        }

        private void Raise()
        {
            foreach (var group in Groups) group.Refresh();
            OnPropertyChanged(nameof(AllChecked));
            OnPropertyChanged(nameof(SelectedCount));
            _changed(this);
        }

        /// <summary>语言切换后刷新分组标题。</summary>
        public void RefreshTexts()
        {
            foreach (var group in Groups) group.RefreshTitle();
        }
    }
}
