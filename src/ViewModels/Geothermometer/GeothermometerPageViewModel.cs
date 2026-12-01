using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Messages;
using GeoChemistryNexus.Models;
using GeoChemistryNexus.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GeoChemistryNexus.Views;
using Microsoft.Win32;
using unvell.ReoGrid;
using unvell.ReoGrid.Events;

namespace GeoChemistryNexus.ViewModels
{
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "WPF binding requires instance members.")]
    public partial class GeothermometerPageViewModel : ObservableObject,
        IRecipient<DeveloperModeChangedMessage>,
        IRecipient<GeoTMineralCategoryUpdatedMessage>
    {
        /// <summary>计算表格（表头与单元格）字号，单位 DIP，与软件界面一致。</summary>

        /// <summary>
        /// 搜索防抖间隔，避免每个按键都重建侧栏绑定
        /// </summary>
        private static readonly TimeSpan SearchDebounceInterval = TimeSpan.FromMilliseconds(200);
        private const int MinimumLoadingSkeletonMilliseconds = 180;

        private Worksheet? _rowExpansionWorksheet;
        private DispatcherTimer? _searchDebounceTimer;
        private int _searchFilterVersion;
        private bool _isUpdatingTagFilters;
        private bool _isUpdatingCapabilityFilters;
        /// <summary>
        /// 侧栏一级区块（收藏 / 官方 / 自定义），各含二级类别分组
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<GeoTSidebarSectionViewModel> sidebarSections = new();

        /// <summary>
        /// 当前选中的 GTM
        /// </summary>
        [ObservableProperty]
        private Geothermometer? selectedPlugin;

        /// <summary>
        /// 是否显示帮助文档区域（选中温压计时显示；计算界面内可再次打开）
        /// </summary>
        [ObservableProperty]
        private bool isHelpDocVisible;

        /// <summary>
        /// 是否进入整页计算界面（应用模板后占满页面，返回后回到模板库）
        /// </summary>
        [ObservableProperty]
        private bool isCalculationWorkspaceVisible;

        [ObservableProperty]
        private bool isWorkspaceTransitionLoading;

        [ObservableProperty]
        private bool isWorkspaceTransitionToLibrary;

        /// <summary>
        /// 帮助文档是否正在异步加载（控制帮助区遮罩）
        /// </summary>
        [ObservableProperty]
        private bool isHelpDocLoading;

        /// <summary>
        /// 计算详情是否正在异步加载（详情面板进度遮罩）
        /// </summary>
        [ObservableProperty]
        private bool isCalculationDetailsLoading;

        /// <summary>
        /// 当前选中的温压计是否已应用（控制顶部按钮显示逻辑）
        /// </summary>
        [ObservableProperty]
        private bool isPluginApplied;

        /// <summary>
        /// 是否正在检查更新
        /// </summary>
        [ObservableProperty]
        private bool isCheckingUpdates;

        /// <summary>
        /// 更新遮罩层是否可见
        /// </summary>
        [ObservableProperty]
        private bool isUpdateOverlayVisible;

        /// <summary>
        /// 更新进度（0-100）
        /// </summary>
        [ObservableProperty]
        private double updateProgress;

        /// <summary>
        /// 更新进度条是否为不确定模式（检查更新阶段）
        /// </summary>
        [ObservableProperty]
        private bool isUpdateProgressIndeterminate = true;

        /// <summary>
        /// 更新状态文本
        /// </summary>
        [ObservableProperty]
        private string updateStatusText = string.Empty;

        /// <summary>
        /// 可用更新数量（未安装 + 可更新）
        /// </summary>
        [ObservableProperty]
        private int availableUpdateCount;

        /// <summary>
        /// 「更新」菜单：批量下载未安装是否可见
        /// </summary>
        [ObservableProperty]
        private bool isBatchDownloadMenuVisible;

        /// <summary>
        /// 「更新」菜单：批量更新过期是否可见
        /// </summary>
        [ObservableProperty]
        private bool isBatchUpdateMenuVisible;

        /// <summary>
        /// 未下载模板数量
        /// </summary>
        [ObservableProperty]
        private int notInstalledCount;

        /// <summary>
        /// 可更新模板数量
        /// </summary>
        [ObservableProperty]
        private int outdatedCount;

        /// <summary>
        /// 侧栏顶部批量操作快捷胶囊按钮是否可见
        /// </summary>
        [ObservableProperty]
        private bool isBatchHeaderButtonVisible;

        /// <summary>
        /// 侧栏顶部批量操作按钮文案
        /// </summary>
        [ObservableProperty]
        private string batchActionText = string.Empty;

        /// <summary>
        /// 侧栏顶部批量操作按钮提示
        /// </summary>
        [ObservableProperty]
        private string batchActionTooltip = string.Empty;

        /// <summary>
        /// 侧栏顶部批量操作按钮图标
        /// </summary>
        [ObservableProperty]
        private string batchActionIcon = "\ue64e";

        /// <summary>
        /// 当前选中项是否未安装（右侧「应用」变为「下载」，帮助区显示占位）
        /// </summary>
        public bool IsSelectedPluginNotInstalled => SelectedPlugin?.IsNotInstalled == true;

        /// <summary>
        /// 当前选中项是否可更新
        /// </summary>
        public bool IsSelectedPluginUpdateAvailable => SelectedPlugin?.IsUpdateAvailable == true;

        /// <summary>
        /// 模板库帮助区底部「应用」按钮可见（已安装且尚未进入计算界面）
        /// </summary>
        public bool IsApplyButtonVisible =>
            SelectedPlugin != null && !IsPluginApplied && !IsSelectedPluginNotInstalled && !IsSelectedPluginUpgradeBlocked;

        private bool _isSelectedPluginUpgradeBlocked;

        /// <summary>
        /// 当前选中项服务器版本需要更高软件版本，且本地没有可用的旧版：不能下载也不能使用
        /// </summary>
        public bool IsSelectedPluginUpgradeBlocked => _isSelectedPluginUpgradeBlocked;

        /// <summary>
        /// 当前选中项服务器有新版本但需要升级软件（本地可能已有旧版）
        /// </summary>
        public bool IsSelectedPluginRequiresAppUpgrade => SelectedPlugin?.IsRequiresAppUpgrade == true;

        /// <summary>
        /// 需要升级软件的提示文案：本地已有旧版时说明仍可使用旧版，否则说明无法下载和使用
        /// </summary>
        public string SelectedPluginUpgradeHint => LanguageService.GetString(
            IsSelectedPluginUpgradeBlocked ? "status_requires_app_upgrade_hint" : "status_update_requires_app_upgrade_hint",
            "需升级软件");

        /// <summary>
        /// 需要升级软件且本地没有可用旧版（未安装）：不能下载也不能使用。
        /// 是否已安装来自数据库摘要投影（IsInstalledLocally），无需读库。
        /// </summary>
        private static bool IsUpgradeBlocked(Geothermometer? plugin)
            => plugin is { IsRequiresAppUpgrade: true, IsInstalledLocally: false };

        /// <summary>
        /// 顶部「下载」按钮可见（未安装）
        /// </summary>
        public bool IsDownloadSelectedButtonVisible =>
            SelectedPlugin != null && IsSelectedPluginNotInstalled;

        /// <summary>
        /// 搜索文本
        /// </summary>
        [ObservableProperty]
        private string searchText = string.Empty;

        /// <summary>
        /// 搜索/筛选无结果时显示反馈提示
        /// </summary>
        [ObservableProperty]
        private bool isSearchNoResults;

        /// <summary>
        /// 标签筛选菜单是否打开
        /// </summary>
        [ObservableProperty]
        private bool isTagFilterMenuOpen;

        /// <summary>
        /// 可选矿物标签筛选项（有搜索时来自搜索结果，否则来自全部模板）
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<GeoTTagFilterItemViewModel> availableTagFilters = new();

        /// <summary>
        /// 可选能力标签筛选项（内置 P/T/fO2 始终在前，自定义来自当前搜索结果）
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<GeoTTagFilterItemViewModel> availableCapabilityFilters = new();

        /// <summary>
        /// 是否已启用标签或能力筛选
        /// </summary>
        public bool HasActiveTagFilter =>
            AvailableTagFilters.Any(t => t.IsSelected)
            || AvailableCapabilityFilters.Any(t => t.IsSelected);

        /// <summary>
        /// 是否存在可用矿物标签筛选项
        /// </summary>
        public bool HasAvailableTagFilters => AvailableTagFilters.Count > 0;

        /// <summary>
        /// 是否存在可用能力标签筛选项（通常始终为 true，因内置三项常驻）
        /// </summary>
        public bool HasAvailableCapabilityFilters => AvailableCapabilityFilters.Count > 0;

        /// <summary>
        /// 筛选气泡内的搜索关键字（仅过滤气泡中的候选项，不影响左侧模板列表）
        /// </summary>
        [ObservableProperty]
        private string tagFilterSearchText = string.Empty;

        /// <summary>
        /// 已选的筛选条件数量（矿物标签 + 能力）
        /// </summary>
        public int ActiveTagFilterCount =>
            AvailableTagFilters.Count(t => t.IsSelected)
            + AvailableCapabilityFilters.Count(t => t.IsSelected);

        /// <summary>
        /// 筛选气泡底部的已选摘要
        /// </summary>
        public string TagFilterSelectedSummary => string.Format(
            LanguageService.GetString("geo_filter_selected_count", "已选 {0} 项"),
            ActiveTagFilterCount);

        /// <summary>
        /// 搜索过滤后是否仍有可见的矿物标签
        /// </summary>
        public bool HasVisibleTagFilters => AvailableTagFilters.Any(t => t.IsFilterVisible);

        /// <summary>
        /// 搜索过滤后是否仍有可见的能力标签
        /// </summary>
        public bool HasVisibleCapabilityFilters => AvailableCapabilityFilters.Any(t => t.IsFilterVisible);

        /// <summary>
        /// 有矿物标签但被搜索全部过滤掉
        /// </summary>
        public bool ShowTagFilterNoMatch => HasAvailableTagFilters && !HasVisibleTagFilters;

        /// <summary>
        /// 有能力标签但被搜索全部过滤掉
        /// </summary>
        public bool ShowCapabilityFilterNoMatch => HasAvailableCapabilityFilters && !HasVisibleCapabilityFilters;

        /// <summary>
        /// 矿物标签分组的“全选 / 取消全选”文案
        /// </summary>
        public string TagSelectAllText => GetSelectAllText(AvailableTagFilters);

        /// <summary>
        /// 能力分组的“全选 / 取消全选”文案
        /// </summary>
        public string CapabilitySelectAllText => GetSelectAllText(AvailableCapabilityFilters);

        private static string GetSelectAllText(IEnumerable<GeoTTagFilterItemViewModel> items)
        {
            var visible = items.Where(t => t.IsFilterVisible).ToList();
            bool allSelected = visible.Count > 0 && visible.All(t => t.IsSelected);
            return allSelected
                ? LanguageService.GetString("geo_filter_deselect_all", "取消全选")
                : LanguageService.GetString("geo_filter_select_all", "全选");
        }

        partial void OnTagFilterSearchTextChanged(string value) => ApplyTagFilterSearch();

        partial void OnIsTagFilterMenuOpenChanged(bool value)
        {
            // 气泡关闭时重置气泡内搜索
            if (!value && !string.IsNullOrEmpty(TagFilterSearchText))
                TagFilterSearchText = string.Empty;
        }

        /// <summary>
        /// 按气泡内搜索关键字刷新各候选项的可见性
        /// </summary>
        private void ApplyTagFilterSearch()
        {
            string keyword = (TagFilterSearchText ?? string.Empty).Trim();

            foreach (var item in AvailableTagFilters)
                item.IsFilterVisible = item.MatchesKeyword(keyword);
            foreach (var item in AvailableCapabilityFilters)
                item.IsFilterVisible = item.MatchesKeyword(keyword);

            NotifyTagFilterStateChanged();
        }

        /// <summary>
        /// 通知筛选相关的派生状态变化（角标、摘要、全选文案、空状态）
        /// </summary>
        private void NotifyTagFilterStateChanged()
        {
            OnPropertyChanged(nameof(HasActiveTagFilter));
            OnPropertyChanged(nameof(ActiveTagFilterCount));
            OnPropertyChanged(nameof(TagFilterSelectedSummary));
            OnPropertyChanged(nameof(HasVisibleTagFilters));
            OnPropertyChanged(nameof(HasVisibleCapabilityFilters));
            OnPropertyChanged(nameof(ShowTagFilterNoMatch));
            OnPropertyChanged(nameof(ShowCapabilityFilterNoMatch));
            OnPropertyChanged(nameof(TagSelectAllText));
            OnPropertyChanged(nameof(CapabilitySelectAllText));
        }

        /// <summary>
        /// 已加载的 GTM 总数
        /// </summary>
        [ObservableProperty]
        private int totalPluginCount;

        /// <summary>
        /// 官方温压计数量
        /// </summary>
        [ObservableProperty]
        private int officialPluginCount;

        /// <summary>
        /// 自定义温压计数量
        /// </summary>
        [ObservableProperty]
        private int customPluginCount;

        /// <summary>
        /// 收藏温压计数量
        /// </summary>
        [ObservableProperty]
        private int favoritePluginCount;

        /// <summary>
        /// 是否为开发者模式
        /// </summary>
        [ObservableProperty]
        private bool isDeveloperMode;

        /// <summary>
        /// 中间计算步骤列表（用于详细计算面板展示）
        /// </summary>
        [ObservableProperty]
        private ObservableCollection<CalculationStep> calculationSteps = new();

        /// <summary>
        /// 右侧检查器（计算详情侧边栏）是否展开；与表格控件的 IsInspectorOpen 双向绑定，默认收起。
        /// </summary>
        [ObservableProperty]
        private bool isInspectorOpen = false;

        /// <summary>
        /// 是否有可显示的计算数据
        /// </summary>
        [ObservableProperty]
        private bool hasCalculationData;

        /// <summary>
        /// 上一次用于详细计算的行输入值（语言切换时用于刷新步骤注释）
        /// </summary>
        private double[]? _lastCalculationInputValues;

        /// <summary>
        /// 选中行的描述信息
        /// </summary>
        [ObservableProperty]
        private string selectedRowInfo = string.Empty;

        /// <summary>
        /// 计算详情滚动复位令牌（递增时 View 重置横向/纵向滚动位置）
        /// </summary>
        [ObservableProperty]
        private int detailScrollResetToken;

        /// <summary>
        /// ReoGrid 滚动复位令牌（应用新模板时递增，View 重置表格横向/纵向滚动位置）
        /// </summary>
        [ObservableProperty]
        private int gridScrollResetToken;

        /// <summary>
        /// 当前选中温压计的工作实体（点选时仅摘要；脚本按需补齐）
        /// </summary>
        private GeothermometerEntity? _selectedFullEntity;

        /// <summary>
        /// 上一次已应用的温压计（用于点击确定时恢复）
        /// </summary>
        private Geothermometer? _appliedPlugin;

        /// <summary>
        /// 上一次已应用的温压计对应的工作实体
        /// </summary>
        private GeothermometerEntity? _appliedFullEntity;

        /// <summary>
        /// 帮助文档异步加载取消源（连点时取消上一次）
        /// </summary>
        private CancellationTokenSource? _helpDocLoadCts;

        /// <summary>
        /// 计算详情异步加载取消源（快速切换行时取消上一次）
        /// </summary>
        private CancellationTokenSource? _calculationDetailsLoadCts;
        private DispatcherOperation? _pendingCalculationDetailsRefresh;

        /// <summary>
        /// 当前语言帮助文档 RTF 缓存（key = "{pluginId}|{lang}"）
        /// </summary>
        private readonly Dictionary<string, string> _helpDocRtfCache = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 帮助文档缓存上限，避免长时间切换后占用过多内存
        /// </summary>
        private const int MaxHelpDocCacheEntries = 24;

        /// <summary>
        /// 当前选中 GTM 的显示名称
        /// </summary>
        public string SelectedPluginDisplayName
        {
            get
            {
                if (SelectedPlugin == null) return string.Empty;
                if (!string.IsNullOrEmpty(SelectedPlugin.NameLangKey))
                {
                    var localized = LanguageService.Instance[SelectedPlugin.NameLangKey];
                    if (!string.IsNullOrEmpty(localized)) return localized;
                }
                return SelectedPlugin.Name;
            }
        }

        private RichTextBox? _helpRichTextBox;

        /// <summary>
        /// 标记是否已执行过自动检查更新（每次启动只检查一次）
        /// </summary>
        private static bool _hasAutoCheckedUpdate;

        /// <summary>
        /// 标记当前是否为自动检查更新（区分自动/手动，自动检查时已是最新版不弹窗）
        /// </summary>
        private bool _isAutoChecking;

        /// <summary>
        /// 标记是否正在从持久化状态恢复侧栏（避免恢复过程触发保存）
        /// </summary>
        private bool _isRestoringSidebarState;

        private ReoGridControl? _dataGrid;

        /// <summary>数据表格栏的插入行、删除行、导出和清空。</summary>
        public ReoGridDataActions DataActions { get; }

        public GeothermometerPageViewModel()
        {
            DataActions = new ReoGridDataActions(
                () => _dataGrid,
                exportOverride: ExportCurrentWorksheet,
                clearOverride: ClearCurrentWorksheet);

            // 注册开发者模式消息
            WeakReferenceMessenger.Default.RegisterAll(this);

            // 读取开发者模式配置
            if (bool.TryParse(ConfigHelper.GetConfig(ConfigKeys.DeveloperMode), out bool devMode))
            {
                IsDeveloperMode = devMode;
            }

            // 初始化 GTM 服务
            GeothermometerService.Initialize();

            // 每次进入页面默认展开「官方温压计」一级区块、不选中任何温压计（类别展开状态仍沿用上次）
            var initialSidebarState = GeoTSidebarStateHelper.Load();
            initialSidebarState.ExpandedSection = GeoTSidebarSectionKeys.Official;
            GeoTSidebarStateHelper.Save(initialSidebarState);

            // 加载分组数据（内部会按当前搜索刷新筛选项与列表）
            LoadSidebarSections();

            // 若本地已有 GeoT-List，在后台静默对账一次（创建未安装占位 / 刷新状态，不访问网络），避免进入页面时卡界面
            _ = ReconcileLocalCatalogInBackgroundAsync();

            LanguageService.Instance.PropertyChanged += OnAppLanguageChanged;
        }

        private void OnAppLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "Item[]")
                return;

            ReloadCategoryGroupsAndSelection();
            RefreshAppliedColumnGroups();

            // 语言切换后按新语言重新加载帮助文档（缓存按语言分键）
            if (IsHelpDocVisible && SelectedPlugin != null)
                _ = LoadHelpDocumentAsync(SelectedPlugin.Id, forceReload: false);

            if (_pendingCalculationDetailsRefresh != null || _lastCalculationInputValues == null
                || _selectedFullEntity == null || !HasCalculationData)
                return;

            _ = RefreshCalculationDetailsAsync(
                _selectedFullEntity,
                _lastCalculationInputValues,
                SelectedRowInfo);
        }

        private void ReloadCategoryGroupsAndSelection()
        {
            string? selectedPluginId = SelectedPlugin?.Id;
            string? appliedPluginId = _appliedPlugin?.Id;

            // 语言切换后需重建显示名（标签/类别），不能只做就地过滤
            LoadSidebarSections();

            if (!string.IsNullOrEmpty(selectedPluginId))
            {
                SelectedPlugin = FindPluginById(selectedPluginId);
                OnPropertyChanged(nameof(SelectedPluginDisplayName));
            }

            if (!string.IsNullOrEmpty(appliedPluginId))
            {
                _appliedPlugin = FindPluginById(appliedPluginId);
            }
        }

        private Geothermometer? FindPluginById(string pluginId)
        {
            foreach (var section in SidebarSections)
            {
                foreach (var group in section.CategoryGroups)
                {
                    var plugin = group.Plugins.FirstOrDefault(p => p.Id == pluginId);
                    if (plugin != null)
                        return plugin;
                }
            }

            return null;
        }

        /// <summary>
        /// 在温压计页面首次显示时自动检查更新（仅在开启设置且本次启动尚未检查过时执行）
        /// </summary>
        public async Task CheckUpdatesIfNeededAsync()
        {
            if (_hasAutoCheckedUpdate) return;

            // 配置缺失（旧版配置文件）时按默认开启处理，与图解、EPMA 保持一致
            bool autoCheck = !bool.TryParse(ConfigHelper.GetConfig(ConfigKeys.AutoCheckGtmUpdate), out bool configured) || configured;
            if (autoCheck)
            {
                _hasAutoCheckedUpdate = true;
                _isAutoChecking = true;
                try
                {
                    await CheckForPluginUpdates();
                }
                finally
                {
                    _isAutoChecking = false;
                }
            }
        }

        public void Receive(DeveloperModeChangedMessage message)
        {
            IsDeveloperMode = message.Value;
        }

        public void Receive(GeoTMineralCategoryUpdatedMessage message)
        {
            ReloadCategoryGroupsAndSelection();
        }

        /// <summary>
        /// 设置帮助文档 RichTextBox 引用
        /// </summary>
        public void SetHelpRichTextBox(RichTextBox richTextBox)
        {
            _helpRichTextBox = richTextBox;
        }

        /// <summary>
        /// 加载侧栏三级结构：收藏 / 官方 / 自定义 → 类别 → 温压计列表
        /// </summary>
        private void LoadSidebarSections()
        {
            string? selectedPluginId = SelectedPlugin?.Id;
            string? appliedPluginId = _appliedPlugin?.Id;

            SidebarSections.Clear();

            SidebarSections.Add(BuildSidebarSection(
                GeoTSidebarSectionKeys.Official,
                LanguageService.Instance["geo_section_official"] ?? "在线温压计模板",
                entity => entity.IsOfficial));

            SidebarSections.Add(BuildSidebarSection(
                GeoTSidebarSectionKeys.Custom,
                LanguageService.Instance["geo_section_custom"] ?? "我的温压计模板",
                entity => !entity.IsOfficial));

            SidebarSections.Add(BuildSidebarSection(
                GeoTSidebarSectionKeys.Favorite,
                LanguageService.Instance["favorite_templates"] ?? "收藏",
                entity => entity.IsFavorite));

            foreach (var section in SidebarSections)
            {
                section.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(GeoTSidebarSectionViewModel.IsExpanded)
                        or nameof(GeoTSidebarSectionViewModel.TotalCount))
                    {
                        OnPropertyChanged(nameof(IsCustomEmptyStateVisible));
                        OnPropertyChanged(nameof(IsFavoriteEmptyStateVisible));
                        OnPropertyChanged(nameof(IsSelectHintVisible));
                    }
                };
            }

            ApplyListFilterCore(preserveExpansionState: true);
            ApplySidebarStateFromStorage();
            RefreshPendingInstallMenuVisibility();

            if (!string.IsNullOrEmpty(selectedPluginId))
                SelectedPlugin = FindPluginById(selectedPluginId);

            if (!string.IsNullOrEmpty(appliedPluginId))
                _appliedPlugin = FindPluginById(appliedPluginId);

            NotifySelectedPluginInstallStateChanged();
        }

        private void RefreshPendingInstallMenuVisibility()
        {
            var (notInstalled, outdated) = GeothermometerService.GetPendingInstallCounts();
            NotInstalledCount = notInstalled;
            OutdatedCount = outdated;
            IsBatchDownloadMenuVisible = notInstalled > 0;
            IsBatchUpdateMenuVisible = outdated > 0;
            AvailableUpdateCount = notInstalled + outdated;
            IsBatchHeaderButtonVisible = notInstalled > 0 || outdated > 0;
            UpdateBatchActionProperties();
        }

        private void UpdateBatchActionProperties()
        {
            // 按钮文字与图解 / EPMA 统一为“下载 / 更新全部（N）”；提示文字仍按待办类型区分
            string unifiedText = string.Format(
                LanguageService.GetString("batch_download_update_all", "下载 / 更新全部（{0}）"),
                NotInstalledCount + OutdatedCount);

            if (NotInstalledCount > 0 && OutdatedCount == 0)
            {
                BatchActionIcon = "\ue64e";
                BatchActionText = unifiedText;
                BatchActionTooltip = string.Format(
                    LanguageService.GetString("batch_download_confirm_message", "检测到 {0} 个未下载的新模板，点击批量下载"),
                    NotInstalledCount);
            }
            else if (NotInstalledCount == 0 && OutdatedCount > 0)
            {
                BatchActionIcon = "\ue74b";
                BatchActionText = unifiedText;
                BatchActionTooltip = string.Format(
                    LanguageService.GetString("geo_msg_batch_update_confirm", "检测到 {0} 个可更新的温压计，点击批量更新"),
                    OutdatedCount);
            }
            else if (NotInstalledCount > 0 && OutdatedCount > 0)
            {
                BatchActionIcon = "\ue64e";
                BatchActionText = unifiedText;
                BatchActionTooltip = string.Format(
                    LanguageService.GetString("geo_msg_batch_sync_tooltip", "检测到 {0} 个未下载模板与 {1} 个可更新模板，点击全部更新"),
                    NotInstalledCount,
                    OutdatedCount);
            }
            else
            {
                BatchActionIcon = "\ue64e";
                BatchActionText = string.Empty;
                BatchActionTooltip = string.Empty;
            }
        }

        /// <summary>
        /// 用本地缓存的 GeoT-List 对账数据库（无网络）
        /// </summary>
        private async Task ReconcileLocalCatalogInBackgroundAsync()
        {
            try
            {
                bool changed = await Task.Run(() =>
                {
                    var index = GeothermometerService.TryLoadLocalPluginIndex();
                    if (index?.Plugins == null || index.Plugins.Count == 0)
                        return false;

                    if (!GeothermometerService.SyncOfficialPluginsFromServerList(index))
                        return false;

                    GeothermometerService.ReloadPlugins();
                    return true;
                });

                if (changed)
                    LoadSidebarSections();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GeothermometerPageViewModel] Local catalog reconcile failed: {ex.Message}");
            }
        }

        private void NotifySelectedPluginInstallStateChanged()
        {
            _isSelectedPluginUpgradeBlocked = IsUpgradeBlocked(SelectedPlugin);
            OnPropertyChanged(nameof(IsSelectedPluginNotInstalled));
            OnPropertyChanged(nameof(IsSelectedPluginUpdateAvailable));
            OnPropertyChanged(nameof(IsSelectedPluginUpgradeBlocked));
            OnPropertyChanged(nameof(IsSelectedPluginRequiresAppUpgrade));
            OnPropertyChanged(nameof(SelectedPluginUpgradeHint));
            OnPropertyChanged(nameof(IsApplyButtonVisible));
            OnPropertyChanged(nameof(IsDownloadSelectedButtonVisible));
        }

        /// <summary>
        /// 右侧面板：自定义温压计区块已展开且为空、且未选中温压计时，显示「暂无个人图解」空状态
        /// </summary>
        public bool IsCustomEmptyStateVisible =>
            SelectedPlugin == null
            && SidebarSections.FirstOrDefault(s => s.SectionKey == GeoTSidebarSectionKeys.Custom)
                is { IsExpanded: true, TotalCount: 0 };

        /// <summary>
        /// 右侧面板：收藏区块已展开且为空、且未选中温压计时，显示「还没有收藏的模板」空状态
        /// </summary>
        public bool IsFavoriteEmptyStateVisible =>
            SelectedPlugin == null
            && SidebarSections.FirstOrDefault(s => s.SectionKey == GeoTSidebarSectionKeys.Favorite)
                is { IsExpanded: true, TotalCount: 0 };

        /// <summary>
        /// 右侧面板：未选中温压计且不显示自定义/收藏空状态时，显示「请选择温压计」提示
        /// </summary>
        public bool IsSelectHintVisible => SelectedPlugin == null && !IsCustomEmptyStateVisible && !IsFavoriteEmptyStateVisible;

        partial void OnSelectedPluginChanged(Geothermometer? value)
        {
            OnPropertyChanged(nameof(IsCustomEmptyStateVisible));
            OnPropertyChanged(nameof(IsFavoriteEmptyStateVisible));
            OnPropertyChanged(nameof(IsSelectHintVisible));
            NotifySelectedPluginInstallStateChanged();
        }

        partial void OnIsPluginAppliedChanged(bool value)
        {
            OnPropertyChanged(nameof(IsApplyButtonVisible));
            OnPropertyChanged(nameof(IsDownloadSelectedButtonVisible));
        }

        private static GeoTSidebarSectionViewModel BuildSidebarSection(
            string sectionKey,
            string displayName,
            Func<GeothermometerEntity, bool> entityFilter)
        {
            var section = new GeoTSidebarSectionViewModel
            {
                SectionKey = sectionKey,
                DisplayName = displayName
            };

            foreach (string categoryKey in GeoTCategoryHelper.GetCategoryKeys())
            {
                var plugins = GeothermometerService.LoadedEntities
                    .Where(entityFilter)
                    .Where(e => GeoTCategoryHelper.NormalizeCategoryKey(e.Category) == categoryKey)
                    .Select(e => GeothermometerService.CreateGeothermometerFromEntity(e))
                    .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

                // 始终保留三个固定类别分组，便于筛选时就地更新而不重建整树
                section.CategoryGroups.Add(new CategoryGroupViewModel
                {
                    CategoryKey = categoryKey,
                    DisplayName = GeoTCategoryHelper.GetDisplayName(categoryKey),
                    SectionKey = sectionKey,
                    AllPlugins = plugins,
                    Plugins = new ObservableCollection<Geothermometer>(plugins)
                });
            }

            return section;
        }

        private void UpdatePluginCounts()
        {
            OfficialPluginCount = GeothermometerService.LoadedEntities.Count(e => e.IsOfficial);
            CustomPluginCount = GeothermometerService.LoadedEntities.Count(e => !e.IsOfficial);
            FavoritePluginCount = GeothermometerService.LoadedEntities.Count(e => e.IsFavorite);
            TotalPluginCount = GeothermometerService.LoadedEntities.Count;
        }

        private void ApplySidebarStateFromStorage()
        {
            var state = GeoTSidebarStateHelper.Load();
            state.ExpandedCategoryKeys ??= new List<string>();
            bool hasFilter = !string.IsNullOrWhiteSpace(SearchText) || HasActiveTagFilter;

            _isRestoringSidebarState = true;
            try
            {
                if (hasFilter)
                {
                    ApplyFilterExpansionState();
                }
                else
                {
                    foreach (var section in SidebarSections)
                    {
                        section.IsExpanded = string.Equals(
                            section.SectionKey,
                            state.ExpandedSection,
                            StringComparison.OrdinalIgnoreCase);
                    }

                    if (SidebarSections.All(s => !s.IsExpanded))
                    {
                        var defaultSection = SidebarSections.FirstOrDefault(s =>
                            s.SectionKey == GeoTSidebarSectionKeys.Official);
                        if (defaultSection != null)
                            defaultSection.IsExpanded = true;
                    }

                    foreach (var section in SidebarSections)
                    {
                        foreach (var group in section.CategoryGroups)
                        {
                            string compositeKey = BuildCategoryStateKey(section.SectionKey, group.CategoryKey);
                            group.IsExpanded = state.ExpandedCategoryKeys.Contains(compositeKey);
                        }
                    }
                }

            }
            finally
            {
                _isRestoringSidebarState = false;
            }
        }

        private void ApplyFilterExpansionState()
        {
            foreach (var section in SidebarSections)
                section.IsExpanded = false;

            var firstSectionWithResults = SidebarSections.FirstOrDefault(s => s.TotalCount > 0);
            if (firstSectionWithResults != null)
                firstSectionWithResults.IsExpanded = true;

            foreach (var section in SidebarSections)
            {
                foreach (var group in section.CategoryGroups)
                    group.IsExpanded = group.PluginCount > 0;
            }
        }

        private static string BuildCategoryStateKey(string sectionKey, string categoryKey)
            => $"{sectionKey}:{categoryKey}";

        private void SaveSidebarState()
        {
            if (_isRestoringSidebarState)
                return;

            var state = new GeoTSidebarState
            {
                ExpandedSection = SidebarSections.FirstOrDefault(s => s.IsExpanded)?.SectionKey,
                ExpandedCategoryKeys = SidebarSections
                    .SelectMany(s => s.CategoryGroups
                        .Where(g => g.IsExpanded)
                        .Select(g => BuildCategoryStateKey(s.SectionKey, g.CategoryKey)))
                    .ToList()
            };

            GeoTSidebarStateHelper.Save(state);
        }

        /// <summary>
        /// 收集可用矿物标签与能力标签筛选项。
        /// 有搜索时仅从搜索命中结果取；已勾选项始终保留，避免选项消失后无法取消。
        /// 能力侧：内置 P/T/fO2 始终展示，自定义能力来自当前搜索结果。
        /// </summary>
        private void LoadAvailableTagFilters()
        {
            var previouslySelectedTags = AvailableTagFilters
                .Where(t => t.IsSelected)
                .Select(t => t.StorageKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var previouslySelectedCapabilities = AvailableCapabilityFilters
                .Where(t => t.IsSelected)
                .Select(t => t.StorageKey)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            string? keyword = string.IsNullOrWhiteSpace(SearchText)
                ? null
                : SearchText.Trim().ToLowerInvariant();

            var tagMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var customCapabilityKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 筛选项来自「当前搜索结果」；无搜索时来自全部模板
            foreach (var plugin in EnumerateAllSidebarPlugins())
            {
                if (!MatchesSearch(plugin, keyword))
                    continue;

                foreach (var storageKey in plugin.StorageTags ?? Enumerable.Empty<string>())
                {
                    if (string.IsNullOrWhiteSpace(storageKey))
                        continue;

                    string key = storageKey.Trim();
                    if (!tagMap.ContainsKey(key))
                        tagMap[key] = GeoTMineralCategoryHelper.GetDisplayName(key);
                }

                foreach (var capability in GeoTCapabilityHelper.NormalizeList(plugin.Capabilities))
                {
                    if (!GeoTCapabilityHelper.IsBuiltIn(capability))
                        customCapabilityKeys.Add(capability);
                }
            }

            // 已勾选但不在当前搜索结果中的标签仍保留，便于取消勾选
            foreach (var selectedKey in previouslySelectedTags)
            {
                if (tagMap.ContainsKey(selectedKey))
                    continue;

                tagMap[selectedKey] = GeoTMineralCategoryHelper.GetDisplayName(selectedKey);
            }

            foreach (var selectedKey in previouslySelectedCapabilities)
            {
                string? normalized = GeoTCapabilityHelper.Normalize(selectedKey);
                if (normalized == null || GeoTCapabilityHelper.IsBuiltIn(normalized))
                    continue;
                customCapabilityKeys.Add(normalized);
            }

            // 侧栏尚未建好时（首次初始化），回退到全量实体标签/能力
            if (SidebarSections.Count == 0)
            {
                if (tagMap.Count == 0 && previouslySelectedTags.Count == 0)
                {
                    foreach (var entity in GeothermometerService.LoadedEntities)
                    {
                        foreach (var storageKey in entity.Tags ?? Enumerable.Empty<string>())
                        {
                            if (string.IsNullOrWhiteSpace(storageKey))
                                continue;

                            string key = storageKey.Trim();
                            if (!tagMap.ContainsKey(key))
                                tagMap[key] = GeoTMineralCategoryHelper.GetDisplayName(key);
                        }
                    }
                }

                if (customCapabilityKeys.Count == 0)
                {
                    foreach (var entity in GeothermometerService.LoadedEntities)
                    {
                        foreach (var capability in GeoTCapabilityHelper.NormalizeList(entity.Capabilities))
                        {
                            if (!GeoTCapabilityHelper.IsBuiltIn(capability))
                                customCapabilityKeys.Add(capability);
                        }
                    }
                }
            }

            SyncAvailableTagFilters(tagMap, previouslySelectedTags);
            SyncAvailableCapabilityFilters(customCapabilityKeys, previouslySelectedCapabilities);
        }

        private void SyncAvailableTagFilters(
            Dictionary<string, string> tagMap,
            HashSet<string> previouslySelected)
        {
            var ordered = tagMap
                .OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            bool needsRebuild = AvailableTagFilters.Count != ordered.Count;
            if (!needsRebuild)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    var existing = AvailableTagFilters[i];
                    if (!string.Equals(existing.StorageKey, ordered[i].Key, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(existing.DisplayName, ordered[i].Value, StringComparison.Ordinal))
                    {
                        needsRebuild = true;
                        break;
                    }
                }
            }

            if (!needsRebuild)
            {
                OnPropertyChanged(nameof(HasAvailableTagFilters));
                ApplyTagFilterSearch();
                return;
            }

            _isUpdatingTagFilters = true;
            try
            {
                AvailableTagFilters.Clear();
                foreach (var pair in ordered)
                {
                    AvailableTagFilters.Add(new GeoTTagFilterItemViewModel(OnTagFilterSelectionChanged)
                    {
                        StorageKey = pair.Key,
                        DisplayName = pair.Value,
                        IsSelected = previouslySelected.Contains(pair.Key)
                    });
                }
            }
            finally
            {
                _isUpdatingTagFilters = false;
            }

            OnPropertyChanged(nameof(HasAvailableTagFilters));
            ApplyTagFilterSearch();
        }

        private void SyncAvailableCapabilityFilters(
            HashSet<string> customCapabilityKeys,
            HashSet<string> previouslySelected)
        {
            var ordered = new List<(string Key, string DisplayName, string Tooltip)>();
            foreach (var builtIn in GeoTCapabilityHelper.BuiltInCapabilities)
            {
                ordered.Add((
                    builtIn,
                    GeoTCapabilityHelper.GetDisplayName(builtIn),
                    GeoTCapabilityHelper.GetTooltip(builtIn)));
            }

            foreach (var custom in customCapabilityKeys
                         .OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
            {
                ordered.Add((
                    custom,
                    GeoTCapabilityHelper.GetDisplayName(custom),
                    GeoTCapabilityHelper.GetTooltip(custom)));
            }

            bool needsRebuild = AvailableCapabilityFilters.Count != ordered.Count;
            if (!needsRebuild)
            {
                for (int i = 0; i < ordered.Count; i++)
                {
                    var existing = AvailableCapabilityFilters[i];
                    if (!string.Equals(existing.StorageKey, ordered[i].Key, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(existing.DisplayName, ordered[i].DisplayName, StringComparison.Ordinal)
                        || !string.Equals(existing.Tooltip, ordered[i].Tooltip, StringComparison.Ordinal))
                    {
                        needsRebuild = true;
                        break;
                    }
                }
            }

            if (!needsRebuild)
            {
                OnPropertyChanged(nameof(HasAvailableCapabilityFilters));
                ApplyTagFilterSearch();
                return;
            }

            _isUpdatingCapabilityFilters = true;
            try
            {
                AvailableCapabilityFilters.Clear();
                foreach (var item in ordered)
                {
                    AvailableCapabilityFilters.Add(new GeoTTagFilterItemViewModel(OnTagFilterSelectionChanged)
                    {
                        StorageKey = item.Key,
                        DisplayName = item.DisplayName,
                        Tooltip = item.Tooltip,
                        IsSelected = previouslySelected.Contains(item.Key)
                    });
                }
            }
            finally
            {
                _isUpdatingCapabilityFilters = false;
            }

            OnPropertyChanged(nameof(HasAvailableCapabilityFilters));
            ApplyTagFilterSearch();
        }

        private IEnumerable<Geothermometer> EnumerateAllSidebarPlugins()
        {
            foreach (var section in SidebarSections)
            {
                foreach (var group in section.CategoryGroups)
                {
                    if (group.AllPlugins == null)
                        continue;

                    foreach (var plugin in group.AllPlugins)
                    {
                        if (plugin != null)
                            yield return plugin;
                    }
                }
            }
        }

        partial void OnSearchTextChanged(string value) => ScheduleSearchFilter();

        private void OnTagFilterSelectionChanged()
        {
            if (_isUpdatingTagFilters || _isUpdatingCapabilityFilters)
                return;

            NotifyTagFilterStateChanged();
            // 标签/能力筛选立即生效；搜索仍走防抖
            ApplyListFilter();
        }

        /// <summary>
        /// 批量设置某组筛选项的选中状态（仅可见项），完成后统一刷新一次列表
        /// </summary>
        private void SetVisibleFiltersSelected(IEnumerable<GeoTTagFilterItemViewModel> items, bool selected)
        {
            var targets = items.Where(t => t.IsFilterVisible && t.IsSelected != selected).ToList();
            if (targets.Count == 0)
                return;

            _isUpdatingTagFilters = true;
            _isUpdatingCapabilityFilters = true;
            try
            {
                foreach (var item in targets)
                    item.IsSelected = selected;
            }
            finally
            {
                _isUpdatingTagFilters = false;
                _isUpdatingCapabilityFilters = false;
            }

            NotifyTagFilterStateChanged();
            ApplyListFilter();
        }

        /// <summary>
        /// 全选 / 取消全选当前可见的矿物标签
        /// </summary>
        [RelayCommand]
        private void ToggleSelectAllTags()
        {
            var visible = AvailableTagFilters.Where(t => t.IsFilterVisible).ToList();
            bool allSelected = visible.Count > 0 && visible.All(t => t.IsSelected);
            SetVisibleFiltersSelected(AvailableTagFilters, !allSelected);
        }

        /// <summary>
        /// 全选 / 取消全选当前可见的能力标签
        /// </summary>
        [RelayCommand]
        private void ToggleSelectAllCapabilities()
        {
            var visible = AvailableCapabilityFilters.Where(t => t.IsFilterVisible).ToList();
            bool allSelected = visible.Count > 0 && visible.All(t => t.IsSelected);
            SetVisibleFiltersSelected(AvailableCapabilityFilters, !allSelected);
        }

        /// <summary>
        /// 清除全部标签 / 能力筛选
        /// </summary>
        [RelayCommand]
        private void ClearTagFilters()
        {
            if (!HasActiveTagFilter)
                return;

            _isUpdatingTagFilters = true;
            _isUpdatingCapabilityFilters = true;
            try
            {
                foreach (var item in AvailableTagFilters.Where(t => t.IsSelected))
                    item.IsSelected = false;
                foreach (var item in AvailableCapabilityFilters.Where(t => t.IsSelected))
                    item.IsSelected = false;
            }
            finally
            {
                _isUpdatingTagFilters = false;
                _isUpdatingCapabilityFilters = false;
            }

            NotifyTagFilterStateChanged();
            ApplyListFilter();
        }

        private void ScheduleSearchFilter()
        {
            _searchDebounceTimer ??= new DispatcherTimer
            {
                Interval = SearchDebounceInterval
            };
            _searchDebounceTimer.Tick -= OnSearchDebounceTick;
            _searchDebounceTimer.Tick += OnSearchDebounceTick;
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void OnSearchDebounceTick(object? sender, EventArgs e)
        {
            _searchDebounceTimer?.Stop();
            ApplyListFilter();
        }

        /// <summary>
        /// 根据搜索文本与标签筛选条件刷新列表（就地过滤，不重建侧栏树）。
        /// 搜索与筛选互相约束：列表 = 搜索结果 ∩ 标签筛选；筛选项来自当前搜索结果。
        /// </summary>
        private void ApplyListFilter()
        {
            ApplyListFilterCore(preserveExpansionState: false);
        }

        private void ApplyListFilterCore(bool preserveExpansionState)
        {
            int version = Interlocked.Increment(ref _searchFilterVersion);
            bool hasSearch = !string.IsNullOrWhiteSpace(SearchText);
            bool hasTagFilter = HasActiveTagFilter;
            string? keyword = hasSearch ? SearchText.Trim().ToLowerInvariant() : null;

            // 先按搜索结果刷新筛选项，再按搜索∩筛选刷新列表
            LoadAvailableTagFilters();
            hasTagFilter = HasActiveTagFilter;

            foreach (var section in SidebarSections)
            {
                foreach (var group in section.CategoryGroups)
                {
                    if (version != _searchFilterVersion)
                        return;

                    var source = group.AllPlugins ?? new List<Geothermometer>();
                    var filtered = source
                        .Where(p => p != null && MatchesListFilter(p, keyword))
                        .ToList();

                    SyncObservableCollection(group.Plugins ??= new ObservableCollection<Geothermometer>(), filtered);
                    group.NotifyPluginCountChanged();
                }

                section.NotifyTotalCountChanged();
            }

            UpdatePluginCounts();
            UpdateSearchNoResultsState(hasSearch || hasTagFilter);

            if (!preserveExpansionState && (hasSearch || hasTagFilter))
                ApplyFilterExpansionState();
            else if (!preserveExpansionState && !hasSearch && !hasTagFilter)
                ApplySidebarStateFromStorage();
        }

        private void UpdateSearchNoResultsState(bool hasActiveFilter)
        {
            IsSearchNoResults = hasActiveFilter
                && SidebarSections.Sum(section => section.TotalCount) == 0;
        }

        private static void SyncObservableCollection(
            ObservableCollection<Geothermometer> target,
            IReadOnlyList<Geothermometer> source)
        {
            if (target.Count == source.Count)
            {
                bool identical = true;
                for (int i = 0; i < source.Count; i++)
                {
                    if (!ReferenceEquals(target[i], source[i])
                        && !string.Equals(target[i].Id, source[i].Id, StringComparison.OrdinalIgnoreCase))
                    {
                        identical = false;
                        break;
                    }
                }

                if (identical)
                    return;
            }

            target.Clear();
            foreach (var item in source)
                target.Add(item);
        }

        private bool MatchesListFilter(Geothermometer plugin, string? keyword)
        {
            // 搜索 ∩ 矿物标签(OR) ∩ 能力标签(OR)
            return MatchesSearch(plugin, keyword)
                   && MatchesTagFilter(plugin)
                   && MatchesCapabilityFilter(plugin);
        }

        private static bool MatchesSearch(Geothermometer plugin, string? keyword)
        {
            if (string.IsNullOrEmpty(keyword))
                return true;

            string categoryDisplay = GeoTCategoryHelper.GetDisplayName(plugin.Category) ?? string.Empty;

            return (plugin.Name ?? string.Empty).ToLowerInvariant().Contains(keyword) ||
                   (plugin.TagsDisplayText ?? string.Empty).ToLowerInvariant().Contains(keyword) ||
                   (plugin.CapabilitiesDisplayText ?? string.Empty).ToLowerInvariant().Contains(keyword) ||
                   categoryDisplay.ToLowerInvariant().Contains(keyword) ||
                   (plugin.Author ?? string.Empty).ToLowerInvariant().Contains(keyword) ||
                   plugin.Year.ToString().Contains(keyword);
        }

        private bool MatchesTagFilter(Geothermometer plugin)
        {
            var selectedKeys = AvailableTagFilters
                .Where(t => t.IsSelected)
                .Select(t => t.StorageKey)
                .ToList();

            if (selectedKeys.Count == 0)
                return true;

            if (plugin.StorageTags == null || plugin.StorageTags.Count == 0)
                return false;

            var entityKeys = plugin.StorageTags
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Select(tag => tag.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return selectedKeys.Any(key => entityKeys.Contains(key));
        }

        private bool MatchesCapabilityFilter(Geothermometer plugin)
        {
            var selectedKeys = AvailableCapabilityFilters
                .Where(t => t.IsSelected)
                .Select(t => t.StorageKey)
                .ToList();

            if (selectedKeys.Count == 0)
                return true;

            var entityKeys = GeoTCapabilityHelper.NormalizeList(plugin.Capabilities)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (entityKeys.Count == 0)
                return false;

            return selectedKeys.Any(key => entityKeys.Contains(key));
        }

        /// <summary>
        /// 切换标签筛选菜单显示状态
        /// </summary>
        [RelayCommand]
        private void ToggleTagFilterMenu()
        {
            IsTagFilterMenuOpen = !IsTagFilterMenuOpen;
        }

        /// <summary>
        /// 选中一个 GTM：先响应选中态，再异步加载当前语言帮助文档
        /// </summary>
        [RelayCommand]
        private void SelectPlugin(Geothermometer plugin)
        {
            if (plugin == null || IsWorkspaceTransitionLoading) return;

            SelectedPlugin = plugin;
            IsPluginApplied = false;
            IsCalculationWorkspaceVisible = false;
            _selectedFullEntity = BuildWorkingEntityFromPlugin(plugin);

            OnPropertyChanged(nameof(SelectedPluginDisplayName));
            IsHelpDocVisible = true;
            _ = LoadHelpDocumentAsync(plugin.Id, forceReload: false);
            SaveSidebarState();
        }

        /// <summary>
        /// 关闭计算界面中的帮助文档，回到表格
        /// </summary>
        [RelayCommand]
        private void ConfirmAndShowTable()
        {
            if (_appliedPlugin == null)
            {
                CancelHelpDocLoad();
                IsHelpDocLoading = false;
                IsHelpDocVisible = false;
                return;
            }

            EnterCalculationWorkspace(restoreAppliedPlugin: true);
        }

        /// <summary>
        /// 从整页计算界面返回温压计模板库（确认后退出，保留已应用表格数据）
        /// </summary>
        [RelayCommand]
        private async Task BackToTemplateLibrary()
        {
            if (IsWorkspaceTransitionLoading || !IsCalculationWorkspaceVisible) return;

            bool isConfirmed = await MessageHelper.ShowAsyncDialog(
                LanguageService.GetString("geo_dialog_exit_calculation", "是否退出当前计算界面？"),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);

            if (!isConfirmed) return;

            await RunWorkspaceTransitionAsync(toLibrary: true, () =>
            {
                IsCalculationWorkspaceVisible = false;
                IsPluginApplied = false;

                IsHelpDocVisible = SelectedPlugin != null;
                if (SelectedPlugin is { } plugin)
                    _ = LoadHelpDocumentAsync(plugin.Id, forceReload: false);
            });
        }

        private async Task RunWorkspaceTransitionAsync(bool toLibrary, Action transition)
        {
            if (IsWorkspaceTransitionLoading) return;

            IsWorkspaceTransitionToLibrary = toLibrary;
            IsWorkspaceTransitionLoading = true;
            var showSkeleton = Task.Delay(MinimumLoadingSkeletonMilliseconds);
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                transition();
                await showSkeleton;
                await Dispatcher.Yield(DispatcherPriority.Background);
            }
            finally
            {
                IsWorkspaceTransitionLoading = false;
            }
        }

        /// <summary>
        /// 进入整页计算界面。再次进入同一已应用模板时不重建表格。
        /// </summary>
        private void EnterCalculationWorkspace(bool restoreAppliedPlugin)
        {
            if (restoreAppliedPlugin && _appliedPlugin != null)
            {
                SelectedPlugin = _appliedPlugin;
                _selectedFullEntity = _appliedFullEntity;
                OnPropertyChanged(nameof(SelectedPluginDisplayName));
            }

            CancelHelpDocLoad();
            IsHelpDocLoading = false;
            IsHelpDocVisible = false;
            IsPluginApplied = true;
            IsCalculationWorkspaceVisible = true;
        }

        /// <summary>
        /// 切换帮助文档显示状态
        /// </summary>
        [RelayCommand]
        private void ToggleHelpDocument()
        {
            if (SelectedPlugin == null) return;

            if (IsHelpDocVisible)
            {
                CancelHelpDocLoad();
                IsHelpDocLoading = false;
                IsHelpDocVisible = false;
            }
            else
            {
                IsHelpDocVisible = true;
                _ = LoadHelpDocumentAsync(SelectedPlugin.Id, forceReload: false);
            }
        }

        /// <summary>
        /// 异步加载当前语言帮助文档：连点取消上一次，命中缓存则跳过读库
        /// </summary>
        private async Task LoadHelpDocumentAsync(string pluginId, bool forceReload)
        {
            if (_helpRichTextBox == null || string.IsNullOrEmpty(pluginId))
                return;

            CancelHelpDocLoad();
            var cts = new CancellationTokenSource();
            _helpDocLoadCts = cts;
            var token = cts.Token;

            string langCode = LanguageService.GetLanguage();
            string cacheKey = BuildHelpDocCacheKey(pluginId, langCode);

            IsHelpDocLoading = true;
            var showSkeleton = Task.Delay(MinimumLoadingSkeletonMilliseconds, token);
            ClearHelpRichTextBox();

            try
            {
                // 先让出 UI 线程，确保加载遮罩能完成一次渲染
                await Dispatcher.Yield(DispatcherPriority.Background);

                if (token.IsCancellationRequested)
                    return;

                // 未安装：不读库，直接提示下载
                if (SelectedPlugin?.IsNotInstalled == true
                    && string.Equals(SelectedPlugin.Id, pluginId, StringComparison.OrdinalIgnoreCase))
                {
                    ShowHelpDocPlaceholder(
                        LanguageService.GetString(
                            "geo_msg_not_downloaded_please_download",
                            "该模板未下载，请下载使用"));
                    return;
                }

                // 需要升级软件且本地没有旧版：没有可读的帮助文档，提示升级软件
                if (IsSelectedPluginUpgradeBlocked
                    && string.Equals(SelectedPlugin?.Id, pluginId, StringComparison.OrdinalIgnoreCase))
                {
                    ShowHelpDocPlaceholder(SelectedPluginUpgradeHint);
                    return;
                }

                string? rtfContent = null;
                if (!forceReload && _helpDocRtfCache.TryGetValue(cacheKey, out var cached))
                {
                    rtfContent = cached;
                }
                else
                {
                    var entityId = GeothermometerDatabaseService.GenerateId(pluginId);
                    rtfContent = await Task.Run(
                        () => GeothermometerDatabaseService.Instance.GetHelpDocument(entityId, langCode),
                        token).ConfigureAwait(true);
                }

                if (token.IsCancellationRequested)
                    return;

                // 连点后若选中已变，丢弃过期结果
                if (!string.Equals(SelectedPlugin?.Id, pluginId, StringComparison.OrdinalIgnoreCase))
                    return;

                if (!string.IsNullOrEmpty(rtfContent))
                {
                    CacheHelpDocRtf(cacheKey, rtfContent);
                    RtfHelper.LoadRtfString(_helpRichTextBox, rtfContent);
                }
                else
                {
                    ShowHelpDocPlaceholder(LanguageService.Instance["geo_help_no_doc_text"]);
                }
            }
            catch (OperationCanceledException)
            {
                // 连点取消，忽略
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested)
                    return;

                MessageHelper.Error(string.Format(LanguageService.Instance["geo_msg_load_help_doc_failed"], ex.Message));
                ShowHelpDocPlaceholder(LanguageService.Instance["geo_help_no_doc_text"]);
            }
            finally
            {
                if (ReferenceEquals(_helpDocLoadCts, cts) && !token.IsCancellationRequested)
                {
                    try
                    {
                        await showSkeleton;
                        await Dispatcher.Yield(DispatcherPriority.Background);
                    }
                    catch (OperationCanceledException)
                    {
                        // 文档已关闭或有更新的请求接管遮罩。
                    }
                }

                if (ReferenceEquals(_helpDocLoadCts, cts))
                {
                    IsHelpDocLoading = false;
                    _helpDocLoadCts = null;
                }

                cts.Dispose();
            }
        }

        private void CancelHelpDocLoad()
        {
            if (_helpDocLoadCts == null)
                return;

            try
            {
                _helpDocLoadCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 已释放则忽略
            }
        }

        private void ClearHelpRichTextBox()
        {
            if (_helpRichTextBox == null)
                return;

            _helpRichTextBox.Document.Blocks.Clear();
        }

        private void ShowHelpDocPlaceholder(string text)
        {
            if (_helpRichTextBox == null)
                return;

            _helpRichTextBox.Document.Blocks.Clear();
            var run = new Run(text)
            {
                Foreground = Brushes.Gray,
                FontSize = 14
            };
            _helpRichTextBox.Document.Blocks.Add(new Paragraph(run));
        }

        private static string BuildHelpDocCacheKey(string pluginId, string langCode)
            => $"{pluginId}|{langCode}";

        private void CacheHelpDocRtf(string cacheKey, string rtfContent)
        {
            if (_helpDocRtfCache.ContainsKey(cacheKey))
            {
                _helpDocRtfCache[cacheKey] = rtfContent;
                return;
            }

            if (_helpDocRtfCache.Count >= MaxHelpDocCacheEntries)
            {
                var oldestKey = _helpDocRtfCache.Keys.First();
                _helpDocRtfCache.Remove(oldestKey);
            }

            _helpDocRtfCache[cacheKey] = rtfContent;
        }

        private void InvalidateHelpDocCache(string? pluginId = null)
        {
            if (string.IsNullOrEmpty(pluginId))
            {
                _helpDocRtfCache.Clear();
                return;
            }

            string prefix = pluginId + "|";
            var keysToRemove = _helpDocRtfCache.Keys
                .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var key in keysToRemove)
                _helpDocRtfCache.Remove(key);
        }

        /// <summary>
        /// 由侧栏轻量模型构造工作实体（不含脚本与帮助文档）
        /// </summary>
        private static GeothermometerEntity BuildWorkingEntityFromPlugin(Geothermometer plugin)
        {
            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            var summary = GeothermometerService.LoadedEntities
                .FirstOrDefault(e => e.Id == entityId);

            if (summary != null)
            {
                return new GeothermometerEntity
                {
                    Id = summary.Id,
                    PluginId = summary.PluginId,
                    Version = summary.Version,
                    FileHash = summary.FileHash,
                    LastModified = summary.LastModified,
                    IsOfficial = summary.IsOfficial,
                    IsFavorite = summary.IsFavorite,
                    Category = summary.Category,
                    Tags = summary.Tags != null ? new List<string>(summary.Tags) : new List<string>(),
                    Capabilities = GeoTCapabilityHelper.NormalizeList(summary.Capabilities),
                    Name = summary.Name,
                    NameLangKey = summary.NameLangKey,
                    Languages = summary.Languages != null ? new List<string>(summary.Languages) : new List<string>(),
                    NameLang = summary.NameLang != null ? new Dictionary<string, string>(summary.NameLang) : new Dictionary<string, string>(),
                    ReferenceLang = summary.ReferenceLang != null ? new Dictionary<string, string>(summary.ReferenceLang) : new Dictionary<string, string>(),
                    Author = summary.Author,
                    Year = summary.Year,
                    Reference = summary.Reference,
                    IconCode = summary.IconCode,
                    IconColor = summary.IconColor,
                    Headers = summary.Headers != null ? new List<string>(summary.Headers) : new List<string>(),
                    Units = summary.Units != null ? new List<string>(summary.Units) : new List<string>(),
                    Groups = CloneGroups(summary.Groups),
                    ExampleRow = summary.ExampleRow != null ? new List<string>(summary.ExampleRow) : new List<string>(),
                    ExtraExampleRows = CloneExampleRows(summary.ExtraExampleRows),
                    FormulaName = summary.FormulaName,
                    InputColumns = summary.InputColumns != null ? new List<string>(summary.InputColumns) : new List<string>(),
                    AdditionalFormulas = summary.AdditionalFormulas != null
                        ? new List<AdditionalFormula>(summary.AdditionalFormulas)
                        : new List<AdditionalFormula>(),
                    ScriptContent = string.Empty,
                    HelpDocuments = new Dictionary<string, string>()
                };
            }

            return new GeothermometerEntity
            {
                Id = entityId,
                PluginId = plugin.Id,
                Version = plugin.Version,
                IsOfficial = plugin.IsBuiltIn,
                IsFavorite = plugin.IsFavorite,
                Category = plugin.Category,
                Tags = plugin.StorageTags != null ? new List<string>(plugin.StorageTags) : new List<string>(),
                Capabilities = GeoTCapabilityHelper.NormalizeList(plugin.Capabilities),
                Name = plugin.Name,
                NameLangKey = plugin.NameLangKey,
                Languages = plugin.Languages != null ? new List<string>(plugin.Languages) : new List<string>(),
                NameLang = plugin.NameLang != null ? new Dictionary<string, string>(plugin.NameLang) : new Dictionary<string, string>(),
                ReferenceLang = plugin.ReferenceLang != null ? new Dictionary<string, string>(plugin.ReferenceLang) : new Dictionary<string, string>(),
                Author = plugin.Author,
                Year = plugin.Year,
                Reference = plugin.Reference,
                IconCode = plugin.IconCode,
                IconColor = plugin.IconColor,
                Headers = plugin.Headers != null ? new List<string>(plugin.Headers) : new List<string>(),
                Units = plugin.Units != null ? new List<string>(plugin.Units) : new List<string>(),
                Groups = CloneGroups(plugin.Groups),
                ExampleRow = plugin.ExampleRow != null ? new List<string>(plugin.ExampleRow) : new List<string>(),
                ExtraExampleRows = CloneExampleRows(plugin.ExtraExampleRows),
                FormulaName = plugin.FormulaName,
                InputColumns = plugin.InputColumns != null ? new List<string>(plugin.InputColumns) : new List<string>(),
                AdditionalFormulas = plugin.AdditionalFormulas != null
                    ? new List<AdditionalFormula>(plugin.AdditionalFormulas)
                    : new List<AdditionalFormula>(),
                ScriptContent = string.Empty,
                HelpDocuments = new Dictionary<string, string>()
            };
        }

        /// <summary>
        /// 计算/应用前按需补齐脚本内容（不加载帮助文档）
        /// </summary>
        private void EnsureSelectedEntityScriptLoaded()
        {
            if (_selectedFullEntity == null)
                return;

            if (!string.IsNullOrEmpty(_selectedFullEntity.ScriptContent))
                return;

            var withScript = GeothermometerDatabaseService.Instance.GetEntityForRegistration(_selectedFullEntity.Id);
            if (withScript == null || string.IsNullOrEmpty(withScript.ScriptContent))
                return;

            _selectedFullEntity.ScriptContent = withScript.ScriptContent;
            if (withScript.AdditionalFormulas != null && withScript.AdditionalFormulas.Count > 0)
                _selectedFullEntity.AdditionalFormulas = withScript.AdditionalFormulas;
        }

        /// <summary>
        /// 导出指定温压计为包文件（.gtm.zip，内容仍为 zip）
        /// </summary>
        [RelayCommand]
        private async Task ExportPlugin(Geothermometer? plugin)
        {
            plugin ??= SelectedPlugin;
            if (plugin == null)
            {
                MessageHelper.Info(LanguageService.Instance["geo_msg_select_thermometer_first"]);
                return;
            }

            if (plugin.IsNotInstalled)
            {
                MessageHelper.Info(LanguageService.GetString(
                    "geo_msg_not_downloaded_please_download",
                    "该模板未下载，请下载使用"));
                return;
            }

            if (IsUpgradeBlocked(plugin))
            {
                MessageHelper.Info(LanguageService.GetString("status_requires_app_upgrade_hint", "需升级软件"));
                return;
            }

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            var entity = GeothermometerDatabaseService.Instance.GetEntity(entityId);
            if (entity == null)
            {
                MessageHelper.Error(LanguageService.Instance["geo_msg_export_failed"]);
                return;
            }

            try
            {
                string? filePath = await FileHelper.GetSaveFilePath2Async(
                    title: LanguageService.Instance["geo_msg_export_dialog_title"],
                    filter: FileDialogFilterHelper.GeothermometerPackageFiles,
                    defaultExt: "zip",
                    defaultFileName: plugin.Name + TemplatePackageFileExtensions.GeothermometerPrimary);
                if (string.IsNullOrEmpty(filePath)) return;
                filePath = TemplatePackageFileExtensions.WithPrimarySuffix(
                    filePath,
                    TemplatePackageFileExtensions.GeothermometerPrimary);

                await Task.Run(() => GeothermometerService.ExportToZip(entity.Id, filePath));
                MessageHelper.ExportSuccess(LanguageService.Instance["geo_msg_export_success"], filePath);
            }
            catch (Exception ex)
            {
                MessageHelper.Error(string.Format(LanguageService.Instance["geo_msg_export_failed"], ex.Message));
            }
        }

        /// <summary>
        /// 从包文件导入 GTM（支持 .gtm.zip，以及不在界面展示的裸 .zip，可多选）
        /// </summary>
        [RelayCommand]
        private async Task ImportPlugin()
        {
            var openFileDialog = new OpenFileDialog
            {
                Title = LanguageService.Instance["geo_menu_import_zip"],
                Filter = FileDialogFilterHelper.ImportGeothermometerPackages,
                DefaultExt = "zip",
                CheckFileExists = true,
                Multiselect = true
            };

            if (openFileDialog.ShowDialog() != true)
                return;

            await ImportPluginsBatchAsync(openFileDialog.FileNames);
        }

        /// <summary>
        /// 从指定 ZIP 路径导入 GTM（支持拖入文件，可多文件）
        /// </summary>
        [RelayCommand]
        private async Task ImportPluginFromPath(object? parameter)
        {
            var filePaths = ExtractImportFilePaths(parameter);
            if (filePaths.Count == 0)
                return;

            await ImportPluginsBatchAsync(filePaths);
        }

        /// <summary>
        /// 导入后跳转：清除筛选、展开“我的”区块与对应类别，并选中导入的温压计（拖入 / 菜单导入 / 文件关联导入一致）。
        /// </summary>
        private void ShowImportedPlugin(GeothermometerEntity? imported)
        {
            if (imported == null || imported.IsOfficial)
            {
                LoadSidebarSections();
                return;
            }

            // 导入后需要看到新条目：清掉搜索与标签筛选
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                SearchText = string.Empty;
                _searchDebounceTimer?.Stop();
            }
            ClearTagFilters();

            var state = GeoTSidebarStateHelper.Load();
            state.ExpandedSection = GeoTSidebarSectionKeys.Custom;
            state.ExpandedCategoryKeys ??= new List<string>();
            string categoryKey = GeoTCategoryHelper.NormalizeCategoryKey(imported.Category);
            string compositeKey = BuildCategoryStateKey(GeoTSidebarSectionKeys.Custom, categoryKey);
            if (!state.ExpandedCategoryKeys.Contains(compositeKey))
                state.ExpandedCategoryKeys.Add(compositeKey);
            GeoTSidebarStateHelper.Save(state);

            LoadSidebarSections();

            var plugin = FindPluginById(imported.PluginId);
            if (plugin != null)
                SelectPlugin(plugin);
        }

        private static IReadOnlyList<string> ExtractImportFilePaths(object? parameter)
        {
            return parameter switch
            {
                string singlePath when !string.IsNullOrWhiteSpace(singlePath) => new[] { singlePath },
                string[] paths => paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray(),
                IEnumerable<string> paths => paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray(),
                _ => Array.Empty<string>()
            };
        }

        private async Task ImportPluginsBatchAsync(IEnumerable<string> filePaths)
        {
            var existingPaths = filePaths
                .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                .ToList();

            var paths = existingPaths
                .Where(p => TemplatePackageFileExtensions.IsGeothermometerPackagePath(p))
                .ToList();

            // 后缀不符（含其他模块的包）的文件逐个提示，避免静默忽略
            foreach (var rejected in existingPaths.Except(paths))
            {
                MessageHelper.Error($"{Path.GetFileName(rejected)}: {LanguageService.Instance["file_drop_invalid_format"]}");
            }

            if (paths.Count == 0)
                return;

            var confirmation = new TemplateImportConfirmation(paths.Count);
            int successCount = 0;
            GeothermometerEntity? lastImported = null;

            foreach (var filePath in paths)
            {
                try
                {
                    var imported = GeothermometerService.ImportFromZip(filePath, persist: false);

                    // PluginId 相同即视为同一个包：已存在时先提示是否覆盖
                    var existing = GeothermometerService.FindExistingForImport(imported);
                    if (existing != null)
                    {
                        string message = string.Format(
                            LanguageService.Instance["epma_package_replace_confirm"],
                            imported.PluginId,
                            existing.Name, existing.Version,
                            imported.Name, imported.Version);
                        if (!await confirmation.ConfirmReplacementAsync(message))
                            continue;
                    }

                    GeothermometerService.PersistImportedEntity(imported);
                    lastImported = imported;
                    successCount++;
                }
                catch (GeothermometerImportException ex)
                {
                    string message = ex.Reason switch
                    {
                        GeothermometerImportFailureReason.VersionIncompatible =>
                            LanguageService.Instance["template_version_too_high"],
                        _ => LanguageService.Instance["geo_msg_import_invalid_format"]
                    };
                    MessageHelper.Error($"{Path.GetFileName(filePath)}: {message}");
                }
                catch (InvalidOperationException ex)
                {
                    MessageHelper.Error($"{Path.GetFileName(filePath)}: {string.Format(LanguageService.Instance["geo_msg_import_formula_name_rejected"], ex.Message)}");
                }
                catch (Exception ex)
                {
                    MessageHelper.Error($"{Path.GetFileName(filePath)}: {string.Format(LanguageService.Instance["geo_msg_import_failed_detail"], ex.Message)}");
                }
            }

            if (successCount <= 0)
                return;

            // 覆盖导入后，重新从数据库加载帮助文档。
            InvalidateHelpDocCache();
            ShowImportedPlugin(lastImported);

            if (successCount == 1 && paths.Count == 1)
            {
                MessageHelper.Success(LanguageService.Instance["geo_msg_import_success"]);
                return;
            }

            MessageHelper.Success(string.Format(
                LanguageService.Instance["geo_msg_batch_import_success"],
                successCount));
        }

        /// <summary>
        /// 应用选中的 GTM 到 ReoGrid 表格
        /// </summary>
        [RelayCommand]
        private async Task ApplyPlugin(ReoGridControl reoGridControl)
        {
            if (SelectedPlugin is not { } plugin || reoGridControl == null || IsWorkspaceTransitionLoading) return;

            if (plugin.IsNotInstalled)
            {
                await DownloadPluginAsync(plugin);
                return;
            }

            if (IsUpgradeBlocked(plugin))
            {
                MessageHelper.Warning(LanguageService.GetString("status_requires_app_upgrade_hint", "需升级软件"));
                return;
            }

            try
            {
                // 重置会覆盖当前表格，仍需确认；首次应用直接进入计算界面
                if (IsPluginApplied)
                {
                    bool isConfirmed = await MessageHelper.ShowAsyncDialog(
                        LanguageService.Instance["geo_dialog_apply_overwrite"],
                        LanguageService.Instance["Cancel"],
                        LanguageService.Instance["Confirm"]);

                    if (!isConfirmed) return;
                }

                await RunWorkspaceTransitionAsync(toLibrary: false, () =>
                {
                    if (SelectedPlugin is not { } selected || !string.Equals(selected.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))
                        return;

                    // 再次打开已应用的模板时，保留现有工作表及输入。
                    if (!IsPluginApplied && string.Equals(_appliedPlugin?.Id, selected.Id, StringComparison.OrdinalIgnoreCase))
                        EnterCalculationWorkspace(restoreAppliedPlugin: true);
                    else
                        ApplyPluginToWorksheet(reoGridControl, selected);
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("创建表格失败: " + ex.Message);
            }
        }

        private void ApplyPluginToWorksheet(ReoGridControl reoGridControl, Geothermometer plugin)
        {
            // 应用时再按需加载脚本（点选阶段不读 ScriptContent）
            EnsureSelectedEntityScriptLoaded();

            Worksheet? worksheet = reoGridControl.CurrentWorksheet;
            if (worksheet == null)
            {
                if (reoGridControl.Worksheets.Count == 0) return;
                worksheet = reoGridControl.Worksheets[0];
                reoGridControl.CurrentWorksheet = worksheet;
            }

            var currentScale = worksheet.ScaleFactor;
            worksheet.Reset();
            worksheet.ScaleFactor = currentScale;
            worksheet.RowCount = WorksheetDefaultsHelper.GetDefaultRowCount(WorksheetDefaultsHelper.GtmConfigKey);

            // 统一表格外观（与 EPMA 计算表格一致）：数据区默认字体、颜色与行高
            ReoGridTableAppearance.ApplyCellDefaults(worksheet);

            // 设置整个工作表默认居中对齐
            worksheet.SetRangeStyles(RangePosition.EntireRange, new WorksheetRangeStyle
            {
                Flag = PlainStyleFlag.HorizontalAlign,
                HAlign = ReoGridHorAlign.Center
            });

            var headers = plugin.Headers;
            var exampleRow = CommaSeparatedListHelper.AlignToHeaderCount(headers, plugin.ExampleRow);

            // 只保留模板定义的列，表格之外未设定的列不显示
            if (headers.Count > 0 && worksheet.ColumnCount != headers.Count)
            {
                worksheet.ColumnCount = headers.Count;
            }

            // 使用 ReoGrid 原生列头作为表头（EPMA 风格）
            worksheet.SetSettings(WorksheetSettings.View_ShowColumnHeader, true);
            for (int i = 0; i < headers.Count; i++)
            {
                // 示例行为公式（以 = 开头）的列即输出结果列，使用结果列表头配色
                var kind = i < exampleRow.Count && exampleRow[i]?.TrimStart().StartsWith("=") == true
                    ? ReoGridColumnKind.Output
                    : ReoGridColumnKind.Input;
                ReoGridTableAppearance.SetColumnHeader(reoGridControl, i, headers[i], kind);
            }
            ReoGridTableAppearance.StyleColumnHeaders(reoGridControl);

            // 模板（格式 1.3）为某些列声明了单位时，单位显示在列名下方；没有单位的列只显示列名。
            // 模板（格式 1.3）为某些列声明了分组时，分组带显示在列名上方，标题按当前界面语言解析。
            SetColumnHeaderExtras(reoGridControl, plugin);

            // 应用后输入列留空，示例数据由顶栏“示例”按钮填充（与 CIPW 一致）；
            // 输出列（示例行里是公式的列）先放好第 1 行的公式，输入为空时结果为空。
            // 数据从工作表第 1 行开始（表头是原生列头），示例公式因此要改写到所在的行号。
            for (int i = 0; i < exampleRow.Count && i < headers.Count; i++)
            {
                if (exampleRow[i]?.TrimStart().StartsWith("=") == true)
                    worksheet[0, i] = GeoTExampleHelper.ShiftFormulaRow(exampleRow[i], 1);
            }

            // 设置列宽和温度列格式
            FitColumnWidths(worksheet, headers);
            for (int i = 0; i < headers.Count; i++)
            {
                if (IsTemperatureHeader(headers[i]))
                {
                    var range = new RangePosition(0, i, worksheet.RowCount, 1);
                    worksheet.SetRangeDataFormat(range,
                        unvell.ReoGrid.DataFormat.CellDataFormatFlag.Number,
                        new unvell.ReoGrid.DataFormat.NumberDataFormatter.NumberFormatArgs
                        {
                            DecimalPlaces = 2
                        });
                }
            }

            // 默认冻结第一列
            if (headers.Count > 0)
            {
                worksheet.FreezeToCell(0, 1);
            }

            AttachWorksheetRowExpansionEvents(worksheet);

            // 记录已应用的温压计，用于再次进入时恢复
            _appliedPlugin = plugin;
            _appliedFullEntity = _selectedFullEntity;

            // 复位 ReoGrid 选区，并通知 View 重置横向/纵向滚动位置
            worksheet.SelectRange(new RangePosition(0, 0, 1, 1));
            GridScrollResetToken++;

            // 应用后进入整页计算界面，并清除上一模板的计算详情
            ClearCalculationData();
            EnterCalculationWorkspace(restoreAppliedPlugin: false);
        }

        /// <summary>
        /// 填充示例数据（顶栏“示例”按钮，与 CIPW 一致）：把当前模板的全部示例写入表格，
        /// 第 1 条来自 ExampleRow，第 2 条起来自附加示例行；输出列的公式按所在行推算。
        /// </summary>
        [RelayCommand]
        private void FillExample(ReoGridControl? reoGridControl)
        {
            var plugin = _appliedPlugin ?? SelectedPlugin;
            var worksheet = reoGridControl?.CurrentWorksheet;
            if (plugin == null || worksheet == null || plugin.Headers.Count == 0)
                return;

            var headers = plugin.Headers;
            var exampleRow = CommaSeparatedListHelper.AlignToHeaderCount(headers, plugin.ExampleRow);
            var exampleRows = GeoTExampleHelper.BuildWorksheetRows(headers, exampleRow, plugin.ExtraExampleRows);

            // 示例行数超过当前表格行数时补行
            if (worksheet.RowCount < exampleRows.Count + 1)
            {
                int previousRowCount = worksheet.RowCount;
                worksheet.RowCount = exampleRows.Count + 1;
                ReoGridTableAppearance.ApplyBodyRowHeight(worksheet, previousRowCount, worksheet.RowCount - previousRowCount);
            }

            for (int row = 0; row < exampleRows.Count; row++)
            {
                for (int i = 0; i < headers.Count && i < worksheet.ColumnCount; i++)
                {
                    string value = exampleRows[row][i];
                    if (value.Length == 0)
                        continue;

                    worksheet[row, i] = value;
                }
            }

            FitColumnWidths(worksheet, headers);
            MessageHelper.Info(string.Format(LanguageService.Instance["epma_examples_loaded"], exampleRows.Count));
        }

        /// <summary>表格表头的单位提供者（模板没有任何单位时不会创建，表头保持原样）。</summary>
        private WorksheetColumnUnitProvider? _columnUnitProvider;

        private void SetColumnHeaderExtras(ReoGridControl grid, Geothermometer plugin)
        {
            var units = CommaSeparatedListHelper.NormalizeUnits(plugin.Headers, plugin.Units);
            var groups = GeoTLocalizationHelper.ResolveGroups(plugin.Headers, plugin.Groups, plugin.Languages);

            if (_columnUnitProvider == null)
            {
                // 即使模板没有单位和分组也要注册：第 1 列通常是样品列（Sample），其列名需要按界面语言显示翻译，列头 Text 不变。
                // 没有单位和分组时列头高度与未注册时完全一致。
                _columnUnitProvider = new WorksheetColumnUnitProvider(localizedLeadingColumns: 1);
                ReoGridTableAppearance.SetColumnHeaderProvider(grid, _columnUnitProvider);
            }
            _columnUnitProvider.SetHeaders(units, groups);
        }

        /// <summary>界面语言切换后，已应用模板的分组带按新语言重新解析（单位不随语言变化）。</summary>
        private void RefreshAppliedColumnGroups()
        {
            if (_columnUnitProvider == null || _appliedPlugin == null) return;

            _columnUnitProvider.SetHeaders(
                CommaSeparatedListHelper.NormalizeUnits(_appliedPlugin.Headers, _appliedPlugin.Units),
                GeoTLocalizationHelper.ResolveGroups(_appliedPlugin.Headers, _appliedPlugin.Groups, _appliedPlugin.Languages));
        }

        private static List<Dictionary<string, string>> CloneGroups(IEnumerable<Dictionary<string, string>>? groups)
            => groups == null
                ? new List<Dictionary<string, string>>()
                : groups.Select(group => group != null ? new Dictionary<string, string>(group) : new Dictionary<string, string>()).ToList();

        private static List<List<string>> CloneExampleRows(IEnumerable<List<string>>? rows)
            => rows == null
                ? new List<List<string>>()
                : rows.Select(row => row != null ? new List<string>(row) : new List<string>()).ToList();

        /// <summary>按内容与粗体表头自适应列宽。</summary>
        private static void FitColumnWidths(Worksheet worksheet, IReadOnlyList<string> headers)
        {
            for (int i = 0; i < headers.Count && i < worksheet.ColumnCount; i++)
            {
                worksheet.AutoFitColumnWidth(i);
                var currentWidth = worksheet.GetColumnWidth(i);
                // 列宽需同时容纳粗体列头文字
                var headerWidth = ReoGridTableAppearance.GetHeaderColumnWidth(headers[i], 0, ushort.MaxValue);
                // 第 1 列显示的是翻译后的样品列名，取两者中较宽的，保证任何界面语言下都放得下
                if (i == 0)
                    headerWidth = Math.Max(headerWidth, ReoGridTableAppearance.GetHeaderColumnWidth(
                        BuiltInColumnHeaders.GetDisplayText(headers[i]), 0, ushort.MaxValue));
                worksheet.SetColumnsWidth(i, 1, Math.Max((ushort)(currentWidth + 10), headerWidth));
            }
        }

        /// <summary>刷新：恢复行高与列宽，不改动数据。</summary>
        [RelayCommand]
        private void ResetWorksheetLayout(ReoGridControl? reoGridControl)
        {
            var worksheet = reoGridControl?.CurrentWorksheet;
            var headers = SelectedPlugin?.Headers;
            if (worksheet == null || headers == null || headers.Count == 0) return;

            worksheet.SetRowsHeight(0, worksheet.RowCount, ReoGridTableAppearance.BodyRowHeight);
            FitColumnWidths(worksheet, headers);
            worksheet.RequestInvalidate();
        }

        // ===== 当前单元格编辑栏（与 EPMA 数据工作表顶栏一致） =====

        [ObservableProperty]
        private string selectedCellAddress = "--";

        [ObservableProperty]
        private string selectedCellContent = string.Empty;

        private bool _updatingSelectedCellEditor;

        /// <summary>由 View 在选区变化时调用，刷新编辑栏的地址与内容。</summary>
        public void RefreshSelectedCellEditor(Worksheet? worksheet)
        {
            _updatingSelectedCellEditor = true;
            try
            {
                if (worksheet == null)
                {
                    SelectedCellAddress = "--";
                    SelectedCellContent = string.Empty;
                    return;
                }

                var pos = worksheet.FocusPos;
                if (pos.Row < 0 || pos.Col < 0 || pos.Row >= worksheet.RowCount || pos.Col >= worksheet.ColumnCount)
                {
                    SelectedCellAddress = "--";
                    SelectedCellContent = string.Empty;
                    return;
                }

                var cell = worksheet.Cells[pos.Row, pos.Col];
                SelectedCellAddress = pos.ToAddress();
                SelectedCellContent = cell.HasFormula
                    ? (cell.Formula.StartsWith("=") ? cell.Formula : "=" + cell.Formula)
                    : Convert.ToString(worksheet.GetCellData(pos.Row, pos.Col), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            }
            finally
            {
                _updatingSelectedCellEditor = false;
            }
        }

        partial void OnSelectedCellContentChanged(string value)
        {
            if (_updatingSelectedCellEditor) return;
            var worksheet = _rowExpansionWorksheet;
            if (worksheet == null) return;

            var pos = worksheet.FocusPos;
            if (pos.Row < 0 || pos.Col < 0 || pos.Row >= worksheet.RowCount || pos.Col >= worksheet.ColumnCount) return;

            var current = Convert.ToString(worksheet.GetCellData(pos.Row, pos.Col), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            if (string.Equals(current, value, StringComparison.Ordinal)) return;

            worksheet[pos.Row, pos.Col] = value;
        }

        /// <summary>
        /// 绑定工作表行扩展相关事件（粘贴扩行、末行编辑自动增行）
        /// </summary>
        public void AttachWorksheetRowExpansionEvents(Worksheet? worksheet)
        {
            if (!ReferenceEquals(_rowExpansionWorksheet, worksheet))
                CancelCalculationDetailsLoad();

            if (_rowExpansionWorksheet != null)
            {
                _rowExpansionWorksheet.BeforePaste -= Worksheet_BeforePaste;
                _rowExpansionWorksheet.CellDataChanged -= Worksheet_CellDataChanged;
                _rowExpansionWorksheet.RangeDataChanged -= Worksheet_RangeDataChanged;
            }

            _rowExpansionWorksheet = worksheet;

            if (worksheet == null)
                return;

            worksheet.BeforePaste += Worksheet_BeforePaste;
            worksheet.CellDataChanged += Worksheet_CellDataChanged;
            worksheet.RangeDataChanged += Worksheet_RangeDataChanged;
        }

        private void Worksheet_BeforePaste(object? sender, BeforeRangeOperationEventArgs e)
        {
            if (sender is not Worksheet worksheet)
                return;

            if (!Clipboard.ContainsText())
                return;

            string pasteText = Clipboard.GetText();
            if (string.IsNullOrEmpty(pasteText))
                return;

            var lines = pasteText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            int pastedRowCount = lines.Length;

            if (string.IsNullOrEmpty(lines.Last()))
                pastedRowCount--;

            if (pastedRowCount <= 0)
                return;

            int startRow = worksheet.SelectionRange.Row;
            int requiredTotalRows = startRow + pastedRowCount;

            if (requiredTotalRows > worksheet.RowCount)
            {
                int previousRowCount = worksheet.RowCount;
                worksheet.RowCount = requiredTotalRows;
                ReoGridTableAppearance.ApplyBodyRowHeight(worksheet, previousRowCount, requiredTotalRows - previousRowCount);
            }
        }

        private void Worksheet_CellDataChanged(object? sender, CellEventArgs e)
        {
            if (sender is not Worksheet worksheet)
                return;

            if (!_updatingSelectedCellEditor && e.Cell.Position == worksheet.FocusPos)
            {
                RefreshSelectedCellEditor(worksheet);
            }

            int row = e.Cell.Position.Row;
            if (row >= worksheet.RowCount - 1)
            {
                worksheet.RowCount++;
                ReoGridTableAppearance.ApplyBodyRowHeight(worksheet, worksheet.RowCount - 1, 1);
            }

            QueueCalculationDetailsRefresh(worksheet, row, row);
        }

        private void Worksheet_RangeDataChanged(object? sender, RangeEventArgs e)
        {
            if (sender is Worksheet worksheet)
                QueueCalculationDetailsRefresh(worksheet, e.Range.Row, e.Range.EndRow);
        }

        private void QueueCalculationDetailsRefresh(Worksheet worksheet, int firstRow, int lastRow)
        {
            int selectedRow = worksheet.SelectionRange.Row;
            if (!IsCalculationWorkspaceVisible || selectedRow < firstRow || selectedRow > lastRow
                || _pendingCalculationDetailsRefresh != null)
                return;

            CancelCalculationDetailsLoad();
            // 等表格写完本次编辑，批量粘贴或填充只读取一次选中行。
            _pendingCalculationDetailsRefresh = Dispatcher.CurrentDispatcher.BeginInvoke(() =>
            {
                _pendingCalculationDetailsRefresh = null;
                if (IsCalculationWorkspaceVisible && ReferenceEquals(worksheet, _rowExpansionWorksheet))
                    OnRowSelected(worksheet, worksheet.SelectionRange.Row);
            }, DispatcherPriority.Background);
        }

        /// <summary>
        /// 处理 ReoGrid 行选中事件，提取输入参数并异步计算中间步骤
        /// 由 View 的 code-behind 调用
        /// </summary>
        public void OnRowSelected(Worksheet worksheet, int row)
        {
            _ = OnRowSelectedAsync(worksheet, row);
        }

        private async Task OnRowSelectedAsync(Worksheet worksheet, int row)
        {
            if (_selectedFullEntity == null || worksheet == null || row < 0)
            {
                ClearCalculationData();
                return;
            }

            EnsureSelectedEntityScriptLoaded();

            var inputColumns = _selectedFullEntity.InputColumns;
            if (inputColumns == null || inputColumns.Count == 0)
            {
                ClearCalculationData();
                return;
            }

            var headers = _selectedFullEntity.Headers;
            if (headers == null || headers.Count == 0)
            {
                ClearCalculationData();
                return;
            }

            try
            {
                // 根据 InputColumns 定义，从表头中找到对应列索引，提取该行数据（须在 UI 线程访问 ReoGrid）
                var inputValues = new List<double>();
                bool allValid = true;

                if (!GeothermometerService.TryResolveInputColumnIndices(headers, inputColumns, out var inputIndices))
                {
                    ClearCalculationData();
                    return;
                }

                foreach (int colIndex in inputIndices)
                {
                    var cellData = worksheet.GetCellData(row, colIndex);
                    if (InvariantNumberParser.TryParseCell(cellData, out double val))
                    {
                        inputValues.Add(val);
                    }
                    else
                    {
                        allValid = false;
                        break;
                    }
                }

                if (!allValid || inputValues.Count == 0)
                {
                    ClearCalculationData();
                    return;
                }

                _lastCalculationInputValues = inputValues.ToArray();
                await RefreshCalculationDetailsAsync(
                    _selectedFullEntity,
                    _lastCalculationInputValues,
                    $"Row {row + 1} - {SelectedPluginDisplayName}").ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ViewModel] 详细计算失败: {ex.Message}");
                ClearCalculationData();
            }
        }

        /// <summary>
        /// 后台执行详细计算并回填列表；先让出 UI 以便显示进度遮罩，快速切行时取消上一次。
        /// </summary>
        private async Task RefreshCalculationDetailsAsync(
            GeothermometerEntity entity,
            double[] inputValues,
            string rowInfo)
        {
            CancelCalculationDetailsLoad();
            var cts = new CancellationTokenSource();
            _calculationDetailsLoadCts = cts;
            var token = cts.Token;
            var entityId = entity.Id;

            IsCalculationDetailsLoading = true;

            try
            {
                // 先让出 UI 线程，确保加载遮罩能完成一次渲染
                await Dispatcher.Yield(DispatcherPriority.Render);

                if (token.IsCancellationRequested)
                    return;

                var steps = await Task.Run(
                    () => GeothermometerService.ExecuteDetailedCalculation(entity, inputValues),
                    token).ConfigureAwait(true);

                if (token.IsCancellationRequested)
                    return;

                // 切模板后丢弃过期结果
                if (_selectedFullEntity == null || _selectedFullEntity.Id != entityId)
                    return;

                CalculationSteps.Clear();
                foreach (var step in steps)
                {
                    CalculationSteps.Add(step);
                }

                if (steps.Count > 0)
                {
                    SelectedRowInfo = rowInfo;
                    HasCalculationData = true;
                }
                else
                {
                    ClearCalculationData();
                }
            }
            catch (OperationCanceledException)
            {
                // 快速切行取消，忽略
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ViewModel] 详细计算失败: {ex.Message}");
                if (!token.IsCancellationRequested)
                    ClearCalculationData();
            }
            finally
            {
                if (ReferenceEquals(_calculationDetailsLoadCts, cts))
                {
                    IsCalculationDetailsLoading = false;
                    _calculationDetailsLoadCts = null;
                }

                cts.Dispose();
            }
        }

        private void CancelCalculationDetailsLoad()
        {
            _pendingCalculationDetailsRefresh?.Abort();
            _pendingCalculationDetailsRefresh = null;

            if (_calculationDetailsLoadCts == null)
                return;

            try
            {
                _calculationDetailsLoadCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 已释放则忽略
            }
        }

        /// <summary>
        /// 切换计算详情分组折叠状态（点击分隔标题）。
        /// </summary>
        [RelayCommand]
        private void ToggleCalculationGroup(CalculationStep? separator)
        {
            if (separator == null || !separator.IsSeparator)
                return;

            separator.IsCollapsed = !separator.IsCollapsed;
            CalculationStepHelper.ApplyGroupVisibility(CalculationSteps);
        }

        /// <summary>
        /// 导出计算详情为 CSV。
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanExportOrCopyCalculationDetails))]
        private async Task ExportCalculationDetailsAsync()
        {
            await InspectorDetailsExporter.ExportStepsCsvAsync(CalculationSteps, SelectedRowInfo);
        }

        /// <summary>
        /// 复制计算详情到剪贴板（制表符分隔，便于粘贴到 Excel）。
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanExportOrCopyCalculationDetails))]
        private void CopyCalculationDetails()
        {
            InspectorDetailsExporter.CopyStepsToClipboard(CalculationSteps);
        }

        private bool CanExportOrCopyCalculationDetails()
            => HasCalculationData && CalculationSteps.Count > 0;

        partial void OnHasCalculationDataChanged(bool value)
        {
            ExportCalculationDetailsCommand.NotifyCanExecuteChanged();
            CopyCalculationDetailsCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 清除计算数据，不改变用户当前的详情面板展开/收缩状态。
        /// </summary>
        private void ClearCalculationData()
        {
            CancelCalculationDetailsLoad();
            IsCalculationDetailsLoading = false;
            _lastCalculationInputValues = null;
            CalculationSteps.Clear();
            HasCalculationData = false;
            SelectedRowInfo = string.Empty;
            DetailScrollResetToken++;
            ExportCalculationDetailsCommand.NotifyCanExecuteChanged();
            CopyCalculationDetailsCommand.NotifyCanExecuteChanged();
        }

        private void ShowUpdateOverlay(bool indeterminate, string statusText, double progress = 0)
        {
            if (_isAutoChecking && indeterminate)
                return;

            IsUpdateProgressIndeterminate = indeterminate;
            UpdateProgress = progress;
            UpdateStatusText = statusText;
            IsUpdateOverlayVisible = true;
        }

        private void HideUpdateOverlay()
        {
            IsUpdateOverlayVisible = false;
            IsUpdateCancelable = false;
            IsUpdateProgressIndeterminate = true;
            UpdateProgress = 0;
        }

        /// <summary>批量下载 / 更新进行中，遮罩上显示“取消”按钮。</summary>
        [ObservableProperty]
        private bool isUpdateCancelable;

        private CancellationTokenSource? _batchDownloadCts;

        [RelayCommand]
        private void CancelUpdate() => _batchDownloadCts?.Cancel();

        private static string ShowGeothermometerDownloadResult(
            GeothermometerBatchDownloadResult downloadResult,
            int incompatibleCount = 0)
        {
            var resultMessage = new StringBuilder();
            resultMessage.AppendLine(string.Format(
                LanguageService.Instance["batch_download_success_count"],
                downloadResult.SuccessCount));

            if (downloadResult.RemovalCount > 0)
            {
                resultMessage.AppendLine(string.Format(
                    LanguageService.Instance["geo_msg_update_removed_count"],
                    downloadResult.RemovalCount));
            }

            if (incompatibleCount > 0)
            {
                resultMessage.AppendLine(string.Format(
                    LanguageService.GetString(
                        "update_incompatible_need_app_upgrade_count",
                        "另有 {0} 个因版本过高，当前软件不兼容，请升级软件后再更新。"),
                    incompatibleCount));
            }

            if (downloadResult.Failures.Count > 0)
            {
                resultMessage.AppendLine(string.Format(
                    LanguageService.Instance["batch_download_fail_count"],
                    downloadResult.Failures.Count));
                resultMessage.AppendLine(LanguageService.Instance["geo_msg_update_download_failed_items"]);

                foreach (var failure in downloadResult.Failures.Take(10))
                {
                    resultMessage.AppendLine(string.Format(
                        LanguageService.Instance["geo_msg_update_download_failed_detail"],
                        failure.PluginId,
                        failure.ErrorMessage));
                }

                if (downloadResult.Failures.Count > 10)
                    resultMessage.AppendLine("...");
            }

            string message = resultMessage.ToString().TrimEnd();

            if (downloadResult.Failures.Count > 0
                && downloadResult.SuccessCount == 0
                && downloadResult.RemovalCount == 0
                && incompatibleCount == 0)
            {
                MessageHelper.Error(message);
            }
            else if (downloadResult.Failures.Count > 0 || incompatibleCount > 0)
            {
                MessageHelper.Warning(message);
            }
            else
            {
                MessageHelper.Success(message);
            }

            return message;
        }

        /// <summary>
        /// 检查并同步官方温压计总列表（不对 ZIP 做全量下载）
        /// </summary>
        [RelayCommand]
        private async Task CheckForPluginUpdates()
        {
            if (IsCheckingUpdates) return;

            IsCheckingUpdates = true;
            ShowUpdateOverlay(true, LanguageService.Instance["geo_msg_checking_update"]);

            try
            {
                // 先不下载清单做一次检查：清单已是最新时只请求一次 index；清单有更新时再决定是否下载
                var checkResult = await GeothermometerService.CheckForUpdatesAsync(downloadListIfOutdated: false);
                bool categoriesSynced = checkResult.MineralCategoriesSynced;

                if (checkResult.Status == GeothermometerUpdateCheckStatus.Success && checkResult.ListOutdated)
                {
                    if (_isAutoChecking)
                    {
                        // 自动检查：静默下载，不弹窗打断用户
                        ShowUpdateOverlay(true, LanguageService.Instance["geo_msg_checking_update"]);
                    }
                    else
                    {
                        // 手动检查：弹窗征得用户确认后再下载
                        HideUpdateOverlay();
                        bool confirmed = await MessageHelper.ShowAsyncDialog(
                            LanguageService.GetString(
                                "geo_msg_new_list_version_detected",
                                "检测到温压计模板库有新版本，是否立即更新列表？"),
                            LanguageService.Instance["Cancel"],
                            LanguageService.Instance["Confirm"]);

                        if (!confirmed)
                        {
                            UpdateStatusText = string.Empty;
                            return;
                        }

                        ShowUpdateOverlay(true, LanguageService.Instance["geo_msg_checking_update"]);
                    }

                    checkResult = await GeothermometerService.CheckForUpdatesAsync(downloadListIfOutdated: true);
                    categoriesSynced |= checkResult.MineralCategoriesSynced;
                }

                bool listNeedsReload = categoriesSynced || checkResult.CatalogChanged;

                if (checkResult.Status == GeothermometerUpdateCheckStatus.Failed)
                {
                    UpdateStatusText = LanguageService.Instance["geo_msg_check_update_failed"];
                    MessageHelper.Error($"{UpdateStatusText}: {checkResult.ErrorMessage}");
                    return;
                }

                AvailableUpdateCount = checkResult.NotInstalledCount + checkResult.OutdatedCount;
                RefreshPendingInstallMenuVisibility();

                int incompatibleCount = checkResult.RequiresAppUpgradeCount;

                if (checkResult.ListDownloaded || checkResult.CatalogChanged)
                {
                    UpdateStatusText = LanguageService.GetString(
                        "geo_msg_list_update_success",
                        "温压计列表更新成功");
                    if (_isAutoChecking)
                    {
                        // 自动检查更新成功：与图解一致，发轻量 Toast 提示 新增 / 可更新 / 下架 数量
                        MessageHelper.Info(string.Format(
                            LanguageService.GetString(
                                "template_list_sync_light_tip",
                                "列表已更新，新增 {0} / 可更新 {1} / 下架 {2}"),
                            checkResult.AddedCount,
                            checkResult.OutdatedCount,
                            checkResult.RemovalCount));
                    }
                    else
                    {
                        string detail = string.Format(
                            LanguageService.GetString(
                                "geo_msg_list_sync_summary",
                                "列表已同步。未安装 {0} 个，可更新 {1} 个。"),
                            checkResult.NotInstalledCount,
                            checkResult.OutdatedCount);
                        if (checkResult.RemovalCount > 0)
                        {
                            detail += " " + string.Format(
                                LanguageService.Instance["geo_msg_update_removed_count"],
                                checkResult.RemovalCount);
                        }
                        MessageHelper.Success(detail);
                    }
                }
                else if (incompatibleCount > 0)
                {
                    UpdateStatusText = string.Format(
                        LanguageService.GetString(
                            "update_blocked_need_app_upgrade",
                            "有 {0} 个模板有新版本，当前软件不兼容，请升级软件后再更新。"),
                        incompatibleCount);
                    if (!_isAutoChecking)
                        MessageHelper.Warning(UpdateStatusText);
                }
                else if (checkResult.HasPendingActions)
                {
                    UpdateStatusText = string.Format(
                        LanguageService.GetString(
                            "geo_msg_list_sync_summary",
                            "列表已同步。未安装 {0} 个，可更新 {1} 个。"),
                        checkResult.NotInstalledCount,
                        checkResult.OutdatedCount);
                    if (!_isAutoChecking)
                        MessageHelper.Info(UpdateStatusText);
                }
                else
                {
                    UpdateStatusText = LanguageService.GetString(
                        "geo_msg_list_already_latest",
                        "当前温压计列表已是最新版本");
                    if (!_isAutoChecking)
                        MessageHelper.Info(UpdateStatusText);
                }

                if (listNeedsReload)
                {
                    InvalidateHelpDocCache();
                    ReloadCategoryGroupsAndSelection();
                }
                else
                {
                    RefreshPendingInstallMenuVisibility();
                }
            }
            catch (Exception ex)
            {
                UpdateStatusText = LanguageService.Instance["geo_msg_check_update_failed"];
                MessageHelper.Error($"{UpdateStatusText}: {ex.Message}");
            }
            finally
            {
                HideUpdateOverlay();
                IsCheckingUpdates = false;
            }
        }

        /// <summary>
        /// 侧栏 / 顶部：下载单个未安装官方温压计
        /// </summary>
        [RelayCommand]
        private async Task DownloadPluginAsync(Geothermometer? plugin)
        {
            if (plugin == null || !plugin.IsBuiltIn || !plugin.IsNotInstalled)
                return;

            await DownloadOrUpdatePluginCoreAsync(plugin);
        }

        /// <summary>
        /// 侧栏：更新单个过期官方温压计
        /// </summary>
        [RelayCommand]
        private async Task UpdatePluginAsync(Geothermometer? plugin)
        {
            if (plugin == null || !plugin.IsBuiltIn || !plugin.IsUpdateAvailable)
                return;

            bool confirmed = await MessageHelper.ShowAsyncDialog(
                LanguageService.GetString(
                    "geo_msg_confirm_update_overwrite",
                    "更新将用官方版本覆盖本地内容（含本地修改），是否继续？"),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);
            if (!confirmed)
                return;

            await DownloadOrUpdatePluginCoreAsync(plugin);
        }

        private async Task DownloadOrUpdatePluginCoreAsync(Geothermometer plugin)
        {
            if (IsCheckingUpdates)
                return;

            IsCheckingUpdates = true;
            ShowUpdateOverlay(false, LanguageService.Instance["geo_msg_downloading_update"]);

            try
            {
                var entry = GeothermometerService.FindLocalListEntry(plugin.Id);
                if (entry == null)
                {
                    var (fresh, error) = await GeothermometerService.FetchFreshPluginIndexEntryAsync(plugin.Id);
                    if (!string.IsNullOrEmpty(error) || fresh == null)
                    {
                        MessageHelper.Error(
                            $"{LanguageService.Instance["geo_msg_check_update_failed"]}: {error ?? LanguageService.Instance["force_update_template_not_found"]}");
                        return;
                    }
                    entry = fresh;
                }

                UpdateProgress = 30;
                var result = await GeothermometerService.DownloadPluginWithRefreshAsync(entry);
                UpdateProgress = 100;

                if (result.Success)
                {
                    InvalidateHelpDocCache(plugin.Id);
                    LoadSidebarSections();

                    var refreshed = FindPluginById(plugin.Id);
                    if (refreshed != null)
                    {
                        SelectedPlugin = refreshed;
                        _selectedFullEntity = BuildWorkingEntityFromPlugin(refreshed);
                        OnPropertyChanged(nameof(SelectedPluginDisplayName));
                        if (IsHelpDocVisible)
                            await LoadHelpDocumentAsync(refreshed.Id, forceReload: true);
                    }

                    MessageHelper.Success(string.Format(
                        LanguageService.Instance["geo_msg_update_downloaded"],
                        1));
                }
                else
                {
                    MessageHelper.Error(result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                MessageHelper.Error($"{LanguageService.Instance["geo_msg_check_update_failed"]}: {ex.Message}");
            }
            finally
            {
                HideUpdateOverlay();
                IsCheckingUpdates = false;
            }
        }

        /// <summary>
        /// 批量下载未安装官方温压计
        /// </summary>
        [RelayCommand]
        private async Task BatchDownloadNotInstalledAsync()
        {
            var entries = GeothermometerService.GetNotInstalledPluginEntries();
            if (entries.Count == 0)
            {
                MessageHelper.Info(LanguageService.GetString("no_new_templates_to_download", "没有可下载的新模板"));
                RefreshPendingInstallMenuVisibility();
                return;
            }

            bool confirmed = await MessageHelper.ShowAsyncDialog(
                string.Format(
                    LanguageService.GetString(
                        "batch_download_confirm_message",
                        "检测到 {0} 个未下载的新模板，是否批量下载？"),
                    entries.Count),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);
            if (!confirmed)
                return;

            await RunBatchDownloadAsync(entries);
        }

        /// <summary>
        /// 批量更新过期官方温压计
        /// </summary>
        [RelayCommand]
        private async Task BatchUpdateOutdatedAsync()
        {
            var entries = GeothermometerService.GetOutdatedPluginEntries();
            if (entries.Count == 0)
            {
                MessageHelper.Info(LanguageService.GetString(
                    "geo_msg_no_outdated_to_update",
                    "没有可更新的温压计"));
                RefreshPendingInstallMenuVisibility();
                return;
            }

            bool confirmed = await MessageHelper.ShowAsyncDialog(
                string.Format(
                    LanguageService.GetString(
                        "geo_msg_batch_update_confirm",
                        "检测到 {0} 个可更新的温压计，更新将覆盖本地内容，是否继续？"),
                    entries.Count),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);
            if (!confirmed)
                return;

            await RunBatchDownloadAsync(entries);
        }

        /// <summary>
        /// 侧栏顶部快捷按钮：批量下载未安装或批量更新
        /// </summary>
        [RelayCommand]
        private async Task BatchActionAsync()
        {
            if (IsCheckingUpdates)
                return;

            var (notInstalled, outdated) = GeothermometerService.GetPendingInstallCounts();
            if (notInstalled > 0 && outdated == 0)
            {
                await BatchDownloadNotInstalledAsync();
            }
            else if (notInstalled == 0 && outdated > 0)
            {
                await BatchUpdateOutdatedAsync();
            }
            else if (notInstalled > 0 && outdated > 0)
            {
                var newEntries = GeothermometerService.GetNotInstalledPluginEntries();
                var outdatedEntries = GeothermometerService.GetOutdatedPluginEntries();
                var allEntries = newEntries.Concat(outdatedEntries).ToList();

                if (allEntries.Count == 0)
                {
                    RefreshPendingInstallMenuVisibility();
                    return;
                }

                string confirmMsg = string.Format(
                    LanguageService.GetString(
                        "geo_msg_batch_sync_all_confirm",
                        "检测到 {0} 个未下载模板与 {1} 个可更新模板，是否批量下载与更新？"),
                    newEntries.Count,
                    outdatedEntries.Count);

                bool confirmed = await MessageHelper.ShowAsyncDialog(
                    confirmMsg,
                    LanguageService.Instance["Cancel"],
                    LanguageService.Instance["Confirm"]);
                if (!confirmed)
                    return;

                await RunBatchDownloadAsync(allEntries);
            }
            else
            {
                // 与图解一致：只剩需要升级软件的模板时给出提示
                int blocked = GeothermometerService.GetRequiresAppUpgradeCount();
                if (blocked > 0)
                {
                    MessageHelper.Warning(string.Format(
                        LanguageService.GetString(
                            "update_blocked_need_app_upgrade",
                            "有 {0} 个模板有新版本，当前软件不兼容，请升级软件后再更新。"),
                        blocked));
                }
                RefreshPendingInstallMenuVisibility();
            }
        }

        private async Task RunBatchDownloadAsync(List<PluginIndexEntry> entries)
        {
            if (IsCheckingUpdates || entries == null || entries.Count == 0)
                return;

            IsCheckingUpdates = true;
            _batchDownloadCts?.Dispose();
            _batchDownloadCts = new CancellationTokenSource();
            var batchToken = _batchDownloadCts.Token;
            bool onlyOutdated = GeothermometerService.GetNotInstalledPluginEntries().Count == 0;
            ShowUpdateOverlay(false, LanguageService.Instance["geo_msg_downloading_update"]);
            IsUpdateCancelable = true;

            try
            {
                var progress = new Progress<(int current, int total, string name)>(p =>
                {
                    UpdateProgress = p.total > 0 ? (double)p.current / p.total * 100 : 0;
                    UpdateStatusText = string.Format(
                        LanguageService.Instance["batch_download_progress"],
                        p.current,
                        p.total,
                        p.name);
                });

                var downloadResult = await GeothermometerService.DownloadAndReloadAsync(entries, removals: null, progress, batchToken);
                if (downloadResult.Cancelled)
                {
                    if (downloadResult.SuccessCount > 0)
                    {
                        MessageHelper.Success(string.Format(
                            LanguageService.Instance["batch_download_success_count"],
                            downloadResult.SuccessCount));
                    }
                    MessageHelper.Info(LanguageService.GetString(
                        onlyOutdated ? "batch_update_cancelled" : "batch_download_cancelled", "已取消"));
                    UpdateStatusText = string.Empty;
                }
                else
                {
                    string result = ShowGeothermometerDownloadResult(
                        downloadResult,
                        incompatibleCount: GeothermometerService.GetRequiresAppUpgradeCount());
                    UpdateStatusText = result;
                }

                if (downloadResult.SuccessCount > 0)
                {
                    InvalidateHelpDocCache();
                    ReloadCategoryGroupsAndSelection();
                }
                else
                {
                    RefreshPendingInstallMenuVisibility();
                }
            }
            catch (Exception ex)
            {
                MessageHelper.Error($"{LanguageService.Instance["geo_msg_check_update_failed"]}: {ex.Message}");
            }
            finally
            {
                HideUpdateOverlay();
                IsCheckingUpdates = false;
            }
        }

        /// <summary>
        /// 打开数据文件
        /// </summary>
        [RelayCommand]
        public void OpenExcelFile(ReoGridControl reoGridControl)
        {
            string? filePath = FileHelper.GetFilePath(LanguageService.Instance["csv_file_filter"]);
            if (filePath != null)
            {
                try
                {
                    reoGridControl.Load(filePath);
                    MessageHelper.Success(LanguageService.Instance["geo_msg_import_success"]);
                }
                catch (Exception ex)
                {
                    MessageHelper.Error(string.Format(LanguageService.Instance["geo_free_sheet_import_failed"], ex.Message));
                }
            }
            else
            {
                MessageHelper.Info(LanguageService.Instance["geo_msg_import_cancelled"]);
            }
        }

        /// <summary>由页面在创建表格后调用，供数据表格栏操作当前工作表。</summary>
        public void AttachDataGrid(ReoGridControl grid) => _dataGrid = grid;

        private Task ExportCurrentWorksheet()
            => _dataGrid == null ? Task.CompletedTask : ExportWorksheet(_dataGrid);

        /// <summary>清空当前工作表中的数值，保留已应用模板的列头，并恢复输出列公式。</summary>
        private async Task ClearCurrentWorksheet()
        {
            var grid = _dataGrid;
            var worksheet = grid?.CurrentWorksheet;
            if (worksheet == null) return;

            if (!await MessageHelper.ShowAsyncDialog(
                    LanguageService.Instance["confirm_clear_all_data"],
                    LanguageService.Instance["Cancel"],
                    LanguageService.Instance["Confirm"]))
                return;

            worksheet.ClearRangeContent(RangePosition.EntireRange, CellElementFlag.Data);
            RestoreOutputFormulas(worksheet);
            ClearCalculationData();
            MessageHelper.Success(LanguageService.Instance["all_data_cleared"]);
        }

        private void RestoreOutputFormulas(Worksheet worksheet)
        {
            var plugin = _appliedPlugin;
            if (plugin == null) return;
            var headers = plugin.Headers;
            var exampleRow = CommaSeparatedListHelper.AlignToHeaderCount(headers, plugin.ExampleRow);
            for (int i = 0; i < exampleRow.Count && i < headers.Count && i < worksheet.ColumnCount; i++)
            {
                if (exampleRow[i]?.TrimStart().StartsWith("=") == true)
                    worksheet[0, i] = GeoTExampleHelper.ShiftFormulaRow(exampleRow[i], 1);
            }
        }

        /// <summary>
        /// 导出当前工作表
        /// </summary>
        [RelayCommand]
        public async Task ExportWorksheet(ReoGridControl reoGridControl)
        {
            var worksheet = reoGridControl.CurrentWorksheet;
            if (worksheet == null) return;

            string? tempFilePath = await FileHelper.GetSaveFilePath2Async(
                title: LanguageService.Instance["geo_msg_csv_save_title"],
                filter: LanguageService.Instance["csv_file_filter"],
                defaultExt: ".csv",
                defaultFileName: worksheet.Name);
            if (string.IsNullOrEmpty(tempFilePath)) return;

            try
            {
                var csvContent = BuildWorksheetCsv(worksheet, _appliedPlugin?.Headers);
                await Task.Run(() => File.WriteAllText(tempFilePath, csvContent, new UTF8Encoding(true)));
                MessageHelper.ExportSuccess(LanguageService.Instance["geo_msg_export_success"], tempFilePath);
            }
            catch (Exception ex)
            {
                MessageHelper.Error(string.Format(LanguageService.Instance["geo_msg_export_failed"], ex.Message));
            }
        }

        private static string BuildWorksheetCsv(Worksheet worksheet, IReadOnlyList<string>? templateHeaders)
        {
            var range = worksheet.UsedRange;
            var csvBuilder = new StringBuilder();

            // 模板列名存放在 ReoGrid 原生列头中，导出时单独写入表头行。
            bool hasHeaders = templateHeaders is { Count: > 0 };
            int firstRow = hasHeaders ? 0 : range.Row;
            int firstCol = hasHeaders ? 0 : range.Col;
            int lastCol = hasHeaders ? Math.Max(range.EndCol, templateHeaders!.Count - 1) : range.EndCol;

            if (hasHeaders)
            {
                var headerValues = new List<string>();
                for (int c = firstCol; c <= lastCol; c++)
                    headerValues.Add(ReoGridFormatHelper.EscapeCsvCell(templateHeaders!.ElementAtOrDefault(c) ?? string.Empty));
                csvBuilder.AppendLine(string.Join(",", headerValues));
            }

            for (int r = firstRow; r <= range.EndRow; r++)
            {
                var rowValues = new List<string>();
                for (int c = firstCol; c <= lastCol; c++)
                    rowValues.Add(ReoGridFormatHelper.EscapeCsvCell(worksheet.GetCellText(r, c) ?? string.Empty));
                csvBuilder.AppendLine(string.Join(",", rowValues));
            }

            return csvBuilder.ToString();
        }

        /// <summary>
        /// 新建工作表
        /// </summary>
        [RelayCommand]
        public void CreateWorkSheet(ReoGridControl reoGridControl)
        {
            try
            {
                Worksheet newWorksheet = reoGridControl.CreateWorksheet();
                newWorksheet.RowCount = WorksheetDefaultsHelper.GetDefaultRowCount(WorksheetDefaultsHelper.GtmConfigKey);
                reoGridControl.Worksheets.Add(newWorksheet);
                reoGridControl.CurrentWorksheet = newWorksheet;
            }
            catch (Exception ex)
            {
                throw new Exception(string.Format(LanguageService.Instance["geo_msg_create_table_failed"], ex.Message));
            }
        }

        // ==================== 温压计管理 ====================

        /// <summary>
        /// 打开自由温压计表格窗口
        /// </summary>
        [RelayCommand]
        private void OpenFreeSheet()
        {
            GeothermometerFreeSheetWindow.ShowOrActivate();
        }

        /// <summary>
        /// 新建温压计（打开编辑器窗口）
        /// </summary>
        [RelayCommand]
        private void CreateCustomThermometer()
        {
            var editorVm = new GeothermometerEditorViewModel
            {
                OnSaved = () =>
                {
                    // SaveEntity 已增量 UpsertLoadedPlugin
                    InvalidateHelpDocCache();
                    LoadSidebarSections();
                }
            };

            var window = new GeothermometerEditorWindow(editorVm)
            {
                Owner = Application.Current.MainWindow
            };
            WindowActivationHelper.AttachOwnerFocusPreservation(window, window.Owner);
            window.ShowDialog();
        }

        /// <summary>
        /// 编辑温压计（支持官方和自定义）
        /// </summary>
        [RelayCommand]
        private void EditCustomThermometer(Geothermometer plugin)
        {
            if (plugin == null || plugin.IsNotInstalled) return;

            if (IsUpgradeBlocked(plugin))
            {
                MessageHelper.Info(LanguageService.GetString("status_requires_app_upgrade_hint", "需升级软件"));
                return;
            }

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            var entity = GeothermometerDatabaseService.Instance.GetEntity(entityId);
            if (entity == null) return;

            var editorVm = new GeothermometerEditorViewModel
            {
                OnSaved = () =>
                {
                    // SaveEntity 已增量 UpsertLoadedPlugin
                    InvalidateHelpDocCache(plugin.Id);
                    LoadSidebarSections();
                }
            };
            editorVm.LoadEntity(entity);

            var window = new GeothermometerEditorWindow(editorVm)
            {
                Owner = Application.Current.MainWindow
            };
            WindowActivationHelper.AttachOwnerFocusPreservation(window, window.Owner);
            window.ShowDialog();
        }

        /// <summary>
        /// 删除“我的”温压计。官方温压计不能直接删除：需先“移除在线温压计模板”变为我的温压计后再删除（与图解、EPMA 一致）。
        /// </summary>
        [RelayCommand]
        private async Task DeleteCustomThermometer(Geothermometer plugin)
        {
            if (plugin == null) return;
            if (plugin.IsBuiltIn) return;

            string typeLabel = LanguageService.Instance["geo_label_custom"];
            bool confirmed = await MessageHelper.ShowAsyncDialog(
                string.Format(LanguageService.Instance["geo_dialog_delete_thermometer"], typeLabel, plugin.Name),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);

            if (!confirmed) return;

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            if (GeothermometerService.DeleteEntity(entityId))
            {
                InvalidateHelpDocCache(plugin.Id);
                if (string.Equals(_appliedPlugin?.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _appliedPlugin = null;
                    _appliedFullEntity = null;
                    IsPluginApplied = false;
                    IsCalculationWorkspaceVisible = false;
                }

                if (string.Equals(SelectedPlugin?.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))
                {
                    CancelHelpDocLoad();
                    IsHelpDocLoading = false;
                    SelectedPlugin = null;
                    _selectedFullEntity = null;
                    IsHelpDocVisible = false;
                    IsCalculationWorkspaceVisible = false;
                }

                LoadSidebarSections();
                MessageHelper.Success(LanguageService.Instance["geo_msg_delete_success"]);
            }
        }

        /// <summary>
        /// 开发者模式：强制从服务器重新下载官方温压计模板
        /// </summary>
        [RelayCommand]
        private async Task ForceUpdatePlugin(Geothermometer plugin)
        {
            if (plugin == null || !plugin.IsBuiltIn || plugin.IsNotInstalled || !AppCultureRegistry.IsDeveloperModeEnabled())
                return;

            if (IsCheckingUpdates)
                return;

            // 强制更新会覆盖本地内容，先确认
            bool forceConfirmed = await MessageHelper.ShowAsyncDialog(
                LanguageService.GetString(
                    "geo_msg_confirm_update_overwrite",
                    "更新将用官方版本覆盖本地内容（含本地修改），是否继续？"),
                LanguageService.Instance["Cancel"],
                LanguageService.Instance["Confirm"]);
            if (!forceConfirmed)
                return;

            IsCheckingUpdates = true;
            ShowUpdateOverlay(true, LanguageService.Instance["geo_msg_downloading_update"]);

            try
            {
                var (entry, errorMessage) = await GeothermometerService.FetchFreshPluginIndexEntryAsync(plugin.Id);

                if (!string.IsNullOrEmpty(errorMessage))
                {
                    MessageHelper.Error($"{LanguageService.Instance["geo_msg_check_update_failed"]}: {errorMessage}");
                    return;
                }

                if (entry == null)
                {
                    MessageHelper.Error(LanguageService.Instance["force_update_template_not_found"]);
                    return;
                }

                var result = await GeothermometerService.DownloadPluginAsync(entry);

                if (result.Success)
                {
                    // DownloadPluginAsync 已增量 UpsertLoadedPlugin
                    InvalidateHelpDocCache(plugin.Id);
                    LoadSidebarSections();
                    MessageHelper.Success(string.Format(LanguageService.Instance["geo_msg_update_downloaded"], 1));
                }
                else
                {
                    MessageHelper.Error(result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                MessageHelper.Error($"{LanguageService.Instance["geo_msg_check_update_failed"]}: {ex.Message}");
            }
            finally
            {
                HideUpdateOverlay();
                IsCheckingUpdates = false;
            }
        }

        /// <summary>
        /// 转换为官方温压计
        /// </summary>
        [RelayCommand]
        private async Task ConvertToOfficial(Geothermometer plugin)
        {
            if (plugin == null || plugin.IsBuiltIn || !AppCultureRegistry.IsDeveloperModeEnabled()) return;

            string promoteMessage = string.Format(
                LanguageService.GetString(
                    "confirm_promote_geothermometer",
                    "确定将“{0}”升级为在线温压计模板？它将随官方库一起发布。"),
                plugin.Name);

            // 标识的随机部分不变，只换前缀：本地已有同标识的在线记录时会被替换
            string officialId = GeothermometerService.GetConvertedPluginId(plugin.Id, true);
            if (GeothermometerService.ConvertedTargetExists(plugin.Id, true))
                promoteMessage += "\n" + string.Format(LanguageService.Instance["epma_library_promote_replace"], officialId);

            if (!await MessageHelper.ShowAsyncDialog(
                    promoteMessage,
                    LanguageService.Instance["Cancel"],
                    LanguageService.Instance["Confirm"])) return;

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            if (GeothermometerService.ConvertToOfficial(entityId))
            {
                LoadSidebarSections();
                MessageHelper.Success(LanguageService.Instance["geo_msg_promoted"]);
            }
        }

        /// <summary>
        /// 降级为自定义温压计
        /// </summary>
        [RelayCommand]
        private async Task ConvertToCustom(Geothermometer plugin)
        {
            if (plugin == null || !plugin.IsBuiltIn || plugin.IsNotInstalled || !AppCultureRegistry.IsDeveloperModeEnabled()) return;

            string demoteMessage = LanguageService.Instance["confirm_demote_geothermometer"];

            // 标识的随机部分不变，只换前缀：本地已有同标识的我的记录时会被替换
            string customId = GeothermometerService.GetConvertedPluginId(plugin.Id, false);
            if (GeothermometerService.ConvertedTargetExists(plugin.Id, false))
                demoteMessage += "\n" + string.Format(LanguageService.Instance["epma_library_demote_replace"], customId);

            if (!await MessageHelper.ShowAsyncDialog(
                    demoteMessage,
                    LanguageService.Instance["Cancel"],
                    LanguageService.Instance["Confirm"])) return;

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            if (GeothermometerService.ConvertToCustom(entityId))
            {
                LoadSidebarSections();
                MessageHelper.Success(LanguageService.Instance["geo_msg_demoted"]);
            }
        }

        /// <summary>
        /// 切换收藏状态
        /// </summary>
        [RelayCommand]
        private void ToggleFavorite(Geothermometer? plugin)
        {
            plugin ??= SelectedPlugin;
            if (plugin == null)
                return;

            var entityId = GeothermometerDatabaseService.GenerateId(plugin.Id);
            var entity = GeothermometerDatabaseService.Instance.GetEntity(entityId);
            if (entity == null)
                return;

            entity.IsFavorite = !entity.IsFavorite;
            GeothermometerDatabaseService.Instance.UpsertEntity(entity);

            var loaded = GeothermometerService.LoadedEntities
                .FirstOrDefault(e => string.Equals(e.PluginId, plugin.Id, StringComparison.OrdinalIgnoreCase));
            if (loaded != null)
                loaded.IsFavorite = entity.IsFavorite;

            plugin.IsFavorite = entity.IsFavorite;

            string message = entity.IsFavorite
                ? LanguageService.Instance["favorite_added"]
                : LanguageService.Instance["favorite_removed"];
            MessageHelper.Success(message);

            string? selectedId = SelectedPlugin?.Id;
            SaveSidebarState();
            // 收藏状态变化会影响「收藏」区块成员，需重建侧栏数据源
            LoadSidebarSections();

            if (!string.IsNullOrEmpty(selectedId))
            {
                SelectedPlugin = FindPluginById(selectedId);
                OnPropertyChanged(nameof(SelectedPluginDisplayName));
            }
        }

        /// <summary>
        /// 展开/折叠一级侧栏区块（手风琴：同时仅一个展开）
        /// </summary>
        [RelayCommand]
        private void ToggleSidebarSection(GeoTSidebarSectionViewModel? section)
        {
            if (section == null)
                return;

            bool willExpand = !section.IsExpanded;

            foreach (var item in SidebarSections)
                item.IsExpanded = item == section && willExpand;

            // 展开的区块为空时，清除上一次选中的模板及其说明文档，以便右侧显示空状态
            if (willExpand && section.TotalCount == 0 && !IsCalculationWorkspaceVisible && SelectedPlugin != null)
            {
                CancelHelpDocLoad();
                IsHelpDocLoading = false;
                IsHelpDocVisible = false;
                ClearHelpRichTextBox();
                IsPluginApplied = false;
                SelectedPlugin = null;
                OnPropertyChanged(nameof(SelectedPluginDisplayName));
            }

            SaveSidebarState();
        }

        /// <summary>
        /// 展开/折叠类别分组
        /// </summary>
        [RelayCommand]
        private void ToggleCategoryGroup(CategoryGroupViewModel? group)
        {
            if (group == null)
                return;

            group.IsExpanded = !group.IsExpanded;
            SaveSidebarState();
        }

        /// <summary>
        /// 判断表头是否为温度列（T(℃) 或 T(K)）
        /// </summary>
        private static bool IsTemperatureHeader(string header)
        {
            if (string.IsNullOrWhiteSpace(header))
                return false;

            return header.Contains("T(K)", StringComparison.OrdinalIgnoreCase)
                || header.Contains("T(\u2103)", StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// 温压计标签筛选项 ViewModel
    /// </summary>
    public partial class GeoTTagFilterItemViewModel : ObservableObject
    {
        private readonly Action? _onSelectionChanged;

        public GeoTTagFilterItemViewModel(Action? onSelectionChanged = null)
        {
            _onSelectionChanged = onSelectionChanged;
        }

        public string StorageKey { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public string Tooltip { get; init; } = string.Empty;

        /// <summary>
        /// 条目右侧的次要说明（如能力“P”旁的“压力”）；与名称相同时不显示
        /// </summary>
        public string SecondaryText =>
            string.IsNullOrWhiteSpace(Tooltip) || string.Equals(Tooltip, DisplayName, StringComparison.Ordinal)
                ? string.Empty
                : Tooltip;

        [ObservableProperty]
        private bool isSelected;

        /// <summary>
        /// 是否通过气泡内搜索过滤（false 时在气泡中隐藏）
        /// </summary>
        [ObservableProperty]
        private bool isFilterVisible = true;

        /// <summary>
        /// 名称或说明是否包含关键字（空关键字视为匹配）
        /// </summary>
        public bool MatchesKeyword(string keyword)
        {
            if (string.IsNullOrEmpty(keyword))
                return true;

            return DisplayName.Contains(keyword, StringComparison.CurrentCultureIgnoreCase)
                   || SecondaryText.Contains(keyword, StringComparison.CurrentCultureIgnoreCase);
        }

        partial void OnIsSelectedChanged(bool value) => _onSelectionChanged?.Invoke();
    }

    /// <summary>
    /// 温压计侧栏一级区块 ViewModel（收藏 / 官方 / 自定义）
    /// </summary>
    public partial class GeoTSidebarSectionViewModel : ObservableObject
    {
        public string SectionKey { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        [ObservableProperty]
        private bool isExpanded;

        public ObservableCollection<CategoryGroupViewModel> CategoryGroups { get; } = new();

        public int TotalCount => CategoryGroups.Sum(g => g.PluginCount);

        public void NotifyTotalCountChanged() => OnPropertyChanged(nameof(TotalCount));
    }

    /// <summary>
    /// 温压计类别分组 ViewModel（支持 UI 绑定和展开/折叠）
    /// </summary>
    public partial class CategoryGroupViewModel : ObservableObject
    {
        public string SectionKey { get; set; } = string.Empty;

        public string CategoryKey { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        [ObservableProperty]
        private bool isExpanded;

        /// <summary>
        /// 该分组下的完整列表（筛选前），用于就地过滤
        /// </summary>
        public List<Geothermometer> AllPlugins { get; set; } = new();

        public ObservableCollection<Geothermometer> Plugins { get; set; } = new();

        public int PluginCount => Plugins.Count;

        public void NotifyPluginCountChanged() => OnPropertyChanged(nameof(PluginCount));
    }
}
