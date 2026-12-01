using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoChemistryNexus.Helpers;
using GeoChemistryNexus.Services;
using GeoChemistryNexus.Services.Geochemistry;
using GeoChemistryNexus.Services.Geochemistry.Closure;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GeoChemistryNexus.ViewModels.Geochemistry
{
    /// <summary>向导步骤。CLR：数据 → 预处理 → 结果；ALR：…→ 分母 → 结果；ILR：…→ 分区 → 结果。</summary>
    public enum ClosureStep { Data, Preprocess, Denominator, Partition, Result }

    /// <summary>步骤条上的一项。</summary>
    public sealed record ClosureStepItem(ClosureStep Step, string Label, string Number, bool IsCurrent, bool IsDone, bool IsEnabled);

    /// <summary>下拉框里的一项（序号 + 显示文字）。</summary>
    public sealed record ClosureOption(int Index, string Text);

    /// <summary>计算得到的结果或失败原因。</summary>
    public sealed record ClosureOutcome(LogRatioResult? Result, string? Error)
    {
        public bool IsOk => Result != null;
    }

    public enum SbpMode { Tree, Pivot, Custom }

    /// <summary>
    /// 闭合效应校正（CLR / ALR / ILR）的分步向导。三个工具共用一套流程；主量（wt%）与微量（ppm）两张输入表各自保存数据与预处理设置。
    /// 数值计算全部在 <c>Services/Geochemistry/Closure</c>，这里只管步骤、设置与状态。
    /// </summary>
    public partial class ClosureWorkbenchViewModel : ObservableObject
    {
        private sealed class KindState
        {
            /// <summary>完整的输入表结构（所有列）。</summary>
            public required CompositionSchema FullSchema { get; init; }
            /// <summary>当前参与计算的成分（“选择元素”勾选的子集）；全部勾选时就是 <see cref="FullSchema"/>。</summary>
            public required CompositionSchema Schema { get; set; }
            public required ClosureSettings Settings { get; init; }
            public CompositionTable? Table { get; set; }
            public ClosureInputError? Error { get; set; }
            public int FilledRows { get; set; }
        }

        private readonly Dictionary<CompositionKind, KindState> _states = new()
        {
            [CompositionKind.Major] = new() { FullSchema = CompositionSchema.Major, Schema = CompositionSchema.Major, Settings = ClosureSettings.CreateFor(CompositionSchema.Major) },
            [CompositionKind.Trace] = new() { FullSchema = CompositionSchema.Trace, Schema = CompositionSchema.Trace, Settings = ClosureSettings.CreateFor(CompositionSchema.Trace) },
        };

        private long _version;
        private long _calculationRevision;
        private (string Key, LogRatioContext Context)? _contextCache;
        private (string Key, ClosureOutcome Outcome)? _outcomeCache;

        /// <summary>主量数据表的插入行、删除行、导出和清空。</summary>
        public ReoGridDataActions? MajorDataActions { get; set; }

        /// <summary>微量数据表的插入行、删除行、导出和清空。</summary>
        public ReoGridDataActions? TraceDataActions { get; set; }

        public ClosureWorkbenchViewModel()
        {
            foreach (var kind in new[] { CompositionKind.Major, CompositionKind.Trace })
                _lists[kind] = new ClosureElementList(CompositionSchema.Get(kind), OnElementsChanged);
            KindItems = [new ClosureKindItem(this, CompositionKind.Major), new ClosureKindItem(this, CompositionKind.Trace)];
            RebuildLists();
            LanguageService.Instance.PropertyChanged += OnLanguageChanged;
        }

        // ------------------------------------------------------------------ 事件

        /// <summary>任何会影响界面图表 / 表格的状态变化（视图据此重绘）。</summary>
        public event EventHandler? Changed;

        /// <summary>示例 / 清空：视图需要把表格写入（或清空）对应的工作表。</summary>
        public event Action<CompositionKind, CompositionTable?>? TableReplaced;

        /// <summary>“选择元素”结果变化：视图据此隐藏 / 显示输入表的列，并重新读取表格。</summary>
        public event Action<CompositionKind, IReadOnlyList<int>>? PartsChanged;

        /// <summary>请求退出向导回到工具列表。</summary>
        public event EventHandler? ExitRequested;

        /// <summary>请求打开导出窗口（结果页顶栏的“导出”）。</summary>
        public event EventHandler? ExportRequested;

        /// <summary>结果页提供：把主图保存为 PNG。</summary>
        public Func<string, bool>? PrimaryChartSaver { get; set; }
        public Dictionary<string, Func<string, bool>> ChartSavers { get; } = new();
        public Func<Task>? WaitForResultViewAsync { get; set; }

        // ------------------------------------------------------------------ 基本状态

        public ClosureTool Tool { get; private set; } = ClosureTool.Clr;

        public CompositionKind Kind { get; private set; } = CompositionKind.Major;

        public ClosureStep CurrentStep { get; private set; } = ClosureStep.Data;

        public bool IsDocOpen { get; private set; }

        public bool IsCalculated { get; private set; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanGoNext))]
        private bool _isCalculating;

        private KindState State => _states[Kind];
        public CompositionSchema Schema => State.Schema;
        public ClosureSettings Settings => State.Settings;
        public CompositionTable? Table => State.Table;
        public ClosureInputError? InputError => State.Error;

        public string ToolShort => Tool.ToString().ToUpperInvariant();

        public string Title => ClosureDocuments.Get(ToolId).Title;

        public GeochemistryTool ToolId => Tool switch
        {
            ClosureTool.Clr => GeochemistryTool.Clr,
            ClosureTool.Alr => GeochemistryTool.Alr,
            _ => GeochemistryTool.Ilr,
        };

        public ToolDocument Document => ClosureDocuments.Get(ToolId);

        public bool HasData => Table != null && HasEnoughParts;
        public bool IsMajor => Kind == CompositionKind.Major;
        public bool IsTrace => Kind == CompositionKind.Trace;

        public bool IsDataStep => CurrentStep == ClosureStep.Data && !IsDocOpen;
        public bool IsPreprocessStep => CurrentStep == ClosureStep.Preprocess && !IsDocOpen;
        public bool IsDenominatorStep => CurrentStep == ClosureStep.Denominator && !IsDocOpen;
        public bool IsPartitionStep => CurrentStep == ClosureStep.Partition && !IsDocOpen;
        public bool IsResultStep => CurrentStep == ClosureStep.Result && !IsDocOpen;

        public bool IsAlr => Tool == ClosureTool.Alr;
        public bool IsIlr => Tool == ClosureTool.Ilr;
        public bool IsClr => Tool == ClosureTool.Clr;

        /// <summary>从列表进入某个工具：保留已输入的数据与设置，回到第一步。</summary>
        public void Open(ClosureTool tool)
        {
            Tool = tool;
            CurrentStep = ClosureStep.Data;
            IsDocOpen = false;
            ResetCalculation();
            NotifyAll();
        }

        // ------------------------------------------------------------------ 步骤条

        private IReadOnlyList<ClosureStep> StepOrder => Tool switch
        {
            ClosureTool.Clr => [ClosureStep.Data, ClosureStep.Preprocess, ClosureStep.Result],
            ClosureTool.Alr => [ClosureStep.Data, ClosureStep.Preprocess, ClosureStep.Denominator, ClosureStep.Result],
            _ => [ClosureStep.Data, ClosureStep.Preprocess, ClosureStep.Partition, ClosureStep.Result],
        };

        private static string StepLabel(ClosureStep step) => step switch
        {
            ClosureStep.Data => GeoText.T("gchem_step_data", "Data"),
            ClosureStep.Preprocess => GeoText.T("gchem_step_preprocess", "Preprocessing"),
            ClosureStep.Denominator => GeoText.T("gchem_step_denominator", "Denominator"),
            ClosureStep.Partition => GeoText.T("gchem_step_partition", "Partition"),
            _ => GeoText.T("gchem_step_result", "Result"),
        };

        public IReadOnlyList<ClosureStepItem> Steps
        {
            get
            {
                var order = StepOrder;
                int current = order.ToList().IndexOf(CurrentStep);
                return order.Select((s, i) =>
                {
                    bool done = i < current || (s == ClosureStep.Result && IsCalculated && CurrentStep != ClosureStep.Result);
                    return new ClosureStepItem(s, StepLabel(s), done ? "✓" : (i + 1).ToString(CultureInfo.InvariantCulture), s == CurrentStep, done, CanReach(s));
                }).ToList();
            }
        }

        private bool CanReach(ClosureStep step)
        {
            if (step == ClosureStep.Data) return true;
            if (!HasData) return false;
            return step != ClosureStep.Result || (IsCalculated && Outcome.IsOk);
        }

        public ClosureStep? NextStep
        {
            get
            {
                var order = StepOrder.ToList();
                int i = order.IndexOf(CurrentStep);
                return i >= 0 && i < order.Count - 1 ? order[i + 1] : null;
            }
        }

        /// <summary>下一步按钮上的文字：最后一个准备步骤的按钮是“计算 XXX”。</summary>
        public string NextLabel => GeoText.T("gchem_btn_next", "Next");

        public bool CanGoNext => !IsCalculating && CurrentStep switch
        {
            ClosureStep.Data => HasData,
            ClosureStep.Preprocess => HasData && Problem == null,
            ClosureStep.Denominator => HasData && Problem == null,
            ClosureStep.Partition => HasData && Problem == null && PartitionProblem == null,
            _ => false,
        };

        [RelayCommand]
        private void GoStep(ClosureStep step)
        {
            if (IsCalculating || !CanReach(step)) return;
            CurrentStep = step;
            IsDocOpen = false;
            NotifyAll();
        }

        [RelayCommand]
        private async Task Next()
        {
            if (!CanGoNext || NextStep is not { } next) return;
            if (next == ClosureStep.Result)
            {
                if (Table is { } table) await CalculateResultAsync(table);
                return;
            }
            CurrentStep = next;
            IsDocOpen = false;
            NotifyAll();
        }

        [RelayCommand]
        private void Back()
        {
            var order = StepOrder.ToList();
            int i = order.IndexOf(CurrentStep);
            if (i <= 0) return;
            CurrentStep = order[i - 1];
            NotifyAll();
        }

        public bool CanGoBack => StepOrder.ToList().IndexOf(CurrentStep) > 0;

        public string BackLabel => GeoText.T("gchem_btn_prev", "Previous");

        [RelayCommand]
        private void Exit() => ExitRequested?.Invoke(this, EventArgs.Empty);

        [RelayCommand]
        private void Export()
        {
            if (Result == null) return;
            ExportRequested?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void ToggleDoc()
        {
            IsDocOpen = !IsDocOpen;
            NotifyAll();
        }

        [RelayCommand]
        private void SelectKind(CompositionKind kind)
        {
            if (Kind == kind) return;
            Kind = kind;
            foreach (var list in _lists.Values) list.SearchText = string.Empty;
            ResetCalculation();
            CurrentStep = ClosureStep.Data;
            RebuildLists();
            NotifyAll();
        }

        // ------------------------------------------------------------------ 数据

        public long NextVersion() => ++_version;

        /// <summary>视图把工作表读取的结果交给这里。</summary>
        public void ApplySheetRead(CompositionKind kind, ClosureReadResult read)
        {
            var state = _states[kind];
            state.Table = read.Table;
            state.Error = read.Error;
            state.FilledRows = read.FilledRows;
            if (kind != Kind) return;
            ResetCalculation();
            if (!HasData && CurrentStep != ClosureStep.Data) CurrentStep = ClosureStep.Data;
            NotifyAll();
        }

        [RelayCommand]
        private void FillSample()
        {
            var names = new[]
            {
                GeoText.T("gchem_lith_gabbro", "Gabbro"),
                GeoText.T("gchem_lith_diorite", "Diorite"),
                GeoText.T("gchem_lith_granite", "Granite"),
            };
            // 示例按完整的列生成并写入工作表；参与计算的只是勾选的那些列。
            var table = ClosureSampleData.Generate(State.FullSchema, names, NextVersion());
            var parts = Elements.SelectedParts;
            State.Table = parts.Count == table.PartCount ? table : table.SelectParts(parts, NextVersion());
            State.Error = null;
            State.FilledRows = table.Count;
            ResetCalculation();
            TableReplaced?.Invoke(Kind, table);
            NotifyAll();
            MessageHelper.Success(GeoText.F("gchem_msg_sample_filled", "Sample data filled in: {0} samples × {1} parts.", table.Count, table.PartCount));
        }

        public string KindLabel(CompositionKind kind) => kind == CompositionKind.Major
            ? GeoText.T("gchem_kind_major", "Major elements")
            : GeoText.T("gchem_kind_trace", "Trace elements");

        public string MajorLabel => KindLabel(CompositionKind.Major);
        public string TraceLabel => KindLabel(CompositionKind.Trace);

        // ------------------------------------------------------------------ 选择元素

        /// <summary>弹窗里主量 / 微量分段控件的两项（文字与已选数量）。</summary>
        public IReadOnlyList<ClosureKindItem> KindItems { get; }

        private readonly Dictionary<CompositionKind, ClosureElementList> _lists = new();

        /// <summary>至少要选这么多个元素才能计算。</summary>
        public const int MinParts = 3;

        /// <summary>当前类别的元素勾选列表。</summary>
        public ClosureElementList Elements => _lists[Kind];

        public CompositionSchema FullSchema => State.FullSchema;
        public int SelectedCount => Elements.SelectedCount;
        public int TotalCount => Elements.TotalCount;
        public bool HasEnoughParts => SelectedCount >= MinParts;
        public string KindName => KindLabel(Kind);
        public string SelectedCountText => $"{SelectedCount}/{TotalCount}";

        public string SearchPlaceholder => GeoText.F("gchem_pick_search", "Search elements, e.g. {0} …",
            Kind == CompositionKind.Major ? "SiO₂, MgO" : "La, Zr");

        /// <summary>某一类当前被勾选的成分序号。</summary>
        public IReadOnlyList<int> SelectedParts(CompositionKind kind) => _lists[kind].SelectedParts;

        internal ClosureElementList ElementsOf(CompositionKind kind) => _lists[kind];

        private void OnElementsChanged(ClosureElementList list)
        {
            var kind = list.Kind;
            var state = _states[kind];
            var parts = list.SelectedParts;
            state.Schema = parts.Count == state.FullSchema.PartCount ? state.FullSchema : state.FullSchema.Subset(parts);

            // 视图隐藏 / 显示列并重读表格，读取结果经 ApplySheetRead 回到这里。
            PartsChanged?.Invoke(kind, parts);
            if (state.Table != null && state.Table.PartCount != state.Schema.PartCount) state.Table = null;

            if (kind != Kind) return;
            ResetCalculation();
            if (!HasData && CurrentStep != ClosureStep.Data) CurrentStep = ClosureStep.Data;
            NotifyAll();
        }

        public int KindIndex
        {
            get => (int)Kind;
            set
            {
                if (value < 0 || value > 1 || value == (int)Kind) return;
                SelectKind((CompositionKind)value);
            }
        }

        public string DataSummary => Table == null
            ? GeoText.T("gchem_no_data", "No data yet")
            : GeoText.F("gchem_data_summary", "{0} · {1} samples × {2} parts", KindLabel(Kind), Table.Count, Table.PartCount)
              + (ZeroInfo.Total > 0 ? GeoText.F("gchem_data_summary_zeros", " · {0} zeros", ZeroInfo.Total) : GeoText.T("gchem_data_summary_nozeros", " · no zeros"));

        public ZeroSummary ZeroInfo => Table?.CountZeros(Schema) ?? new ZeroSummary(new int[Schema.PartCount], 0, 0, "");

        /// <summary>数据步骤底部左侧的提示：输入错误 / 零值提示 / 就绪。</summary>
        public string DataHint
        {
            get
            {
                if (InputError is { } e) return DescribeInputError(e);
                if (!HasEnoughParts) return GeoText.F("gchem_pick_too_few", "Select at least {0} {1} (currently {2}).", MinParts, KindName, SelectedCount);
                if (Table == null) return State.FilledRows > 0 ? "" : GeoText.F("gchem_hint_paste", "Paste data into the table (Ctrl+V): {0} columns — sample, group and the {1} parts.", FullSchema.ColumnCount, FullSchema.PartCount);
                var z = ZeroInfo;
                return z.Total > 0
                    ? GeoText.F("gchem_hint_zeros", "The data contain {0} zeros ({1}).", z.Total, z.Text)
                    : GeoText.T("gchem_hint_ready", "Data are ready.");
            }
        }

        public bool DataHintIsError => InputError != null || !HasEnoughParts;

        private string DescribeInputError(ClosureInputError e) => e.Kind switch
        {
            ClosureInputErrorKind.TooFewSamples => GeoText.F("gchem_err_few_samples", "At least {0} samples are required; the table has {1}.", ClosureLimits.MinSamples, e.Count),
            ClosureInputErrorKind.NotANumber => GeoText.F("gchem_err_not_number", "Row {0}, {1} is not a number: “{2}”.", e.Row, e.Part, e.Text),
            ClosureInputErrorKind.NegativeValue => GeoText.F("gchem_err_negative", "Row {0}, {1} is negative: “{2}”.", e.Row, e.Part, e.Text),
            _ => GeoText.F("gchem_err_groups", "There are {0} groups; at most {1} are supported.", e.Count, ClosurePalette.MaxGroups),
        };

        public string UngroupedName => GeoText.T("gchem_ungrouped", "Ungrouped");

        // ------------------------------------------------------------------ 预处理设置

        public IReadOnlyList<string> ZeroOptions { get; private set; } = [];
        public IReadOnlyList<string> KappaOptionTexts { get; private set; } = [];
        public IReadOnlyList<string> LogBaseOptions { get; private set; } = [];

        public int ZeroIndex
        {
            get => (int)Settings.Zero;
            set
            {
                if (value < 0 || value == (int)Settings.Zero) return;
                Settings.Zero = (ZeroHandling)value;
                SettingsChanged();
            }
        }

        public double DetectionLimit
        {
            get => Settings.DetectionLimit;
            set
            {
                if (!(value >= 0) || !double.IsFinite(value) || value == Settings.DetectionLimit) return;
                Settings.DetectionLimit = value;
                SettingsChanged();
            }
        }

        public double ReplaceFraction
        {
            get => Settings.ReplaceFraction;
            set
            {
                if (value == Settings.ReplaceFraction) return;
                Settings.ReplaceFraction = Math.Clamp(value, 50, 90);
                SettingsChanged();
            }
        }

        public bool Reclose
        {
            get => Settings.Reclose;
            set
            {
                if (value == Settings.Reclose) return;
                Settings.Reclose = value;
                SettingsChanged();
            }
        }

        public int KappaIndex
        {
            get => Math.Max(0, Schema.KappaOptions.ToList().IndexOf(Settings.Kappa));
            set
            {
                if (value < 0 || value >= Schema.KappaOptions.Count || Schema.KappaOptions[value] == Settings.Kappa) return;
                Settings.Kappa = Schema.KappaOptions[value];
                SettingsChanged();
            }
        }

        public int LogBaseIndex
        {
            get => (int)Settings.Base;
            set
            {
                if (value < 0 || value == (int)Settings.Base) return;
                Settings.Base = (LogBase)value;
                SettingsChanged();
            }
        }

        public bool UsesMultiplicativeReplacement => Settings.Zero == ZeroHandling.MultiplicativeReplacement;
        public bool UsesKappa => Settings.Reclose;
        public string DeltaText => GeoText.F("gchem_delta", "δ = {0} {1}", Settings.Delta.ToString("G2", CultureInfo.CurrentCulture), Schema.Unit);
        public string FractionText => Settings.ReplaceFraction.ToString("0", CultureInfo.CurrentCulture) + "%";
        public string UnitText => Schema.Unit;

        private void SettingsChanged()
        {
            ResetCalculation();
            NotifyAll();
        }

        /// <summary>预处理设置与数据不相容时的提示；没有问题返回 null。</summary>
        public string? Problem => Settings.Validate(Table, Schema) switch
        {
            null => null,
            { Kind: ClosureProblemKind.ZerosNotHandled } p => GeoText.F("gchem_prob_zeros", "The data contain {0} zeros ({1}); a logarithm cannot be taken of zero. Choose how to handle them.", p.Number, p.Text),
            { Kind: ClosureProblemKind.BadDetectionLimit } => GeoText.T("gchem_prob_dl", "The detection limit must be greater than 0."),
            { } p => GeoText.F("gchem_prob_drop", "Only {0} samples would remain after removing samples with zeros; too few.", p.Number),
        };

        public bool HasProblem => Problem != null;

        /// <summary>底部操作条中间的提示：随步骤变化。</summary>
        public string FooterText => CurrentStep switch
        {
            ClosureStep.Data => DataHint,
            ClosureStep.Preprocess => ParameterText,
            ClosureStep.Denominator => DenominatorFooter,
            ClosureStep.Partition => PartitionFooter,
            _ => ResultParameterText,
        };

        public bool FooterIsError => CurrentStep == ClosureStep.Data && DataHintIsError;

        public string PartitionHint => PartitionProblemText is { } p
            ? GeoText.F("gchem_sbp_invalid", "Invalid: {0}", p)
            : "✓ " + GeoText.T("gchem_sbp_valid", "Valid sequential binary partition.") + " " + GeoText.T("gchem_sbp_help", "Click a cell to cycle + / − / ·; presets turn into “Custom” automatically. The first row must contain all parts; each later row can only split an existing group.");

        public bool PartitionHasError => PartitionProblemText != null;

        public string ParameterText
        {
            get
            {
                var s = Settings;
                string zero = s.Zero switch
                {
                    ZeroHandling.MultiplicativeReplacement => GeoText.T("gchem_zero_mr_short", "Multiplicative replacement") + $" ({DeltaText})",
                    ZeroHandling.DropSamples => GeoText.T("gchem_zero_drop_short", "Remove samples with zeros"),
                    _ => GeoText.T("gchem_zero_none_short", "Zeros not handled"),
                };
                string close = s.Reclose
                    ? GeoText.F("gchem_closure_kappa", "closure κ = {0}", s.Kappa >= 1e6 ? "10⁶" : s.Kappa.ToString("0.##", CultureInfo.CurrentCulture))
                    : GeoText.T("gchem_closure_off", "no re-closure");
                return $"{zero} · {close} · {s.LogName}";
            }
        }

        private void RebuildLists()
        {
            ZeroOptions =
            [
                GeoText.T("gchem_zero_mr", "Multiplicative replacement (recommended)"),
                GeoText.T("gchem_zero_drop", "Remove samples with zeros"),
                GeoText.T("gchem_zero_none", "Do not handle"),
            ];
            LogBaseOptions =
            [
                GeoText.T("gchem_log_e", "Natural log (ln)"),
                "log₂",
                "log₁₀",
            ];
            KappaOptionTexts = Schema.KappaOptions.Select(k => k switch
            {
                >= 1e6 => "10⁶ (ppm)",
                100 when Kind == CompositionKind.Major => "100 (wt%)",
                100 => "100 (%)",
                _ => GeoText.T("gchem_kappa_fraction", "1 (fraction)"),
            }).ToList();
            DenominatorOptions = new[] { new ClosureOption(0, GeoText.T("gchem_den_auto", "Auto (smallest total variance)")) }
                .Concat(Schema.Parts.Select((p, i) => new ClosureOption(i + 1, p.Symbol))).ToList();
            SbpModeOptions =
            [
                GeoText.T("gchem_sbp_tree", "Cluster tree"),
                "Pivot",
                GeoText.T("gchem_sbp_custom", "Custom"),
            ];
        }

        private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != "Item[]") return;
            RebuildLists();
            foreach (var list in _lists.Values) list.RefreshTexts();
            // 语言资源刷新发生在界面线程；列表是新实例，ComboBox 会重新取值。
            NotifyAll();
        }

        // ------------------------------------------------------------------ ALR / ILR 设置

        public IReadOnlyList<ClosureOption> DenominatorOptions { get; private set; } = [];
        public IReadOnlyList<string> SbpModeOptions { get; private set; } = [];

        private int? _denominator;   // null = 自动
        private SbpMode _sbpMode = SbpMode.Tree;
        private int[][]? _customSbp;

        public int DenominatorIndex
        {
            get => _denominator.HasValue ? _denominator.Value + 1 : 0;
            set
            {
                int? v = value <= 0 ? null : value - 1;
                if (v == _denominator) return;
                _denominator = v;
                InvalidateOutcome();
                NotifyAll();
            }
        }

        public int SbpModeIndex
        {
            get => (int)_sbpMode;
            set
            {
                if (value < 0 || value > 2 || value == (int)_sbpMode) return;
                SetSbpMode((SbpMode)value);
            }
        }

        public SbpMode CurrentSbpMode => _sbpMode;

        private void SetSbpMode(SbpMode mode)
        {
            if (mode == SbpMode.Custom)
            {
                if (_customSbp == null && Context != null) _customSbp = CurrentSbp(Context).Select(r => r.ToArray()).ToArray();
                if (_customSbp == null) return;
            }
            _sbpMode = mode;
            InvalidateOutcome();
            NotifyAll();
        }

        public void SelectDenominator(int part)
        {
            DenominatorIndex = part + 1;
        }

        /// <summary>SBP 编辑：点击单元格在 + / − / · 之间切换，预设方案自动转为“自定义”。</summary>
        public void CycleSbpCell(int balance, int part)
        {
            var ctx = Context;
            if (ctx == null) return;
            if (_sbpMode != SbpMode.Custom || _customSbp == null)
            {
                _customSbp = CurrentSbp(ctx).Select(r => r.ToArray()).ToArray();
                _sbpMode = SbpMode.Custom;
            }
            int v = _customSbp[balance][part];
            _customSbp[balance][part] = v == 1 ? -1 : v == -1 ? 0 : 1;
            InvalidateOutcome();
            NotifyAll();
        }

        public int[][]? CurrentSbpMatrix => Context == null ? null : CurrentSbp(Context);

        private int[][] CurrentSbp(LogRatioContext ctx) => BuildSbp(ctx, _sbpMode, _customSbp);

        private static int[][] BuildSbp(LogRatioContext ctx, SbpMode mode, int[][]? customSbp)
        {
            int d = ctx.Prepared.PartCount;
            return mode switch
            {
                SbpMode.Pivot => LogRatioTransforms.PivotSbp(d),
                SbpMode.Custom when customSbp != null && customSbp.Length == d - 1 && customSbp[0].Length == d => customSbp,
                _ => LogRatioTransforms.TreeSbp(ctx.Variation, d),
            };
        }

        public SbpProblem? PartitionProblem
        {
            get
            {
                var ctx = Context;
                return ctx == null ? null : LogRatioTransforms.ValidateSbp(CurrentSbp(ctx), ctx.Prepared.PartCount);
            }
        }

        public string? PartitionProblemText => DescribePartitionProblem(PartitionProblem, Schema.PartCount);

        private static string? DescribePartitionProblem(SbpProblem? problem, int partCount) => problem switch
        {
            null => null,
            { Kind: SbpProblemKind.WrongBalanceCount } => GeoText.F("gchem_sbp_err_count", "The number of balances must be {0}.", partCount - 1),
            { Kind: SbpProblemKind.NeedsBothGroups } p => GeoText.F("gchem_sbp_err_both", "B{0} needs both a + group and a − group.", p.Balance + 1),
            { Kind: SbpProblemKind.NotAnExistingGroup } p => GeoText.F("gchem_sbp_err_group", "The parts of B{0} must be exactly one group produced by an earlier balance.", p.Balance + 1),
            _ => GeoText.T("gchem_sbp_err_unsplit", "Some groups of parts are still unsplit."),
        };

        public string BasisName => _sbpMode switch
        {
            SbpMode.Pivot => "Pivot",
            SbpMode.Custom => GeoText.T("gchem_sbp_custom_basis", "Custom SBP"),
            _ => GeoText.T("gchem_sbp_tree", "Cluster tree"),
        };

        // ------------------------------------------------------------------ 计算

        private void ResetCalculation()
        {
            _denominator = null;
            _sbpMode = SbpMode.Tree;
            _customSbp = null;
            InvalidateOutcome();
            _pcAxesIndex = 0;
            _alrXIndex = 0;
            _alrYIndex = 1;
        }

        private void InvalidateOutcome()
        {
            IsCalculated = false;
            _outcomeCache = null;
            _calculationRevision++;
        }

        private string BaseKey => $"{Kind}|{Table?.Version}|{Settings.CacheKey}";

        private string OutcomeKey => $"{BaseKey}|{Tool}|{_denominator}|{_sbpMode}|{(_customSbp == null ? "" : string.Join(';', _customSbp.Select(r => string.Join(',', r))))}";

        private async Task CalculateResultAsync(CompositionTable table)
        {
            long revision = _calculationRevision;
            string baseKey = BaseKey;
            string outcomeKey = OutcomeKey;
            var tool = Tool;
            var schema = Schema;
            var settings = Settings.Clone();
            var denominator = _denominator;
            var mode = _sbpMode;
            var customSbp = _customSbp?.Select(row => row.ToArray()).ToArray();
            var context = _contextCache is { } cachedContext && cachedContext.Key == baseKey ? cachedContext.Context : null;
            var outcome = _outcomeCache is { } cachedOutcome && cachedOutcome.Key == outcomeKey ? cachedOutcome.Outcome : null;

            IsCalculating = true;
            // 缓存命中时也给遮罩一次完整的显示机会，实际计算与这段时间重叠。
            var showMask = Task.Delay(180);
            try
            {
                if (outcome == null)
                {
                    (context, outcome) = await Task.Run(() =>
                    {
                        var preparedContext = context ?? BuildContext(table, schema, settings);
                        var calculated = preparedContext == null
                            ? new ClosureOutcome(null, null)
                            : CalculateOutcome(preparedContext, tool, denominator, settings.LogName, mode, customSbp);
                        return (preparedContext, calculated);
                    });
                }
                await showMask;
                if (revision != _calculationRevision) return;

                if (context != null) _contextCache = (baseKey, context);
                _outcomeCache = (outcomeKey, outcome);
                IsCalculated = outcome.IsOk;
                if (!IsCalculated)
                {
                    MessageHelper.Error(outcome.Error ?? GeoText.T("calculation_error", "Calculation error"));
                    NotifyAll();
                    return;
                }

                CurrentStep = ClosureStep.Result;
                IsDocOpen = false;
                NotifyAll();
                if (WaitForResultViewAsync is { } waitForView) await waitForView();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Closure calculation failed: " + ex);
                if (revision == _calculationRevision)
                    MessageHelper.Error(GeoText.T("calculation_error", "Calculation error"));
            }
            finally
            {
                IsCalculating = false;
            }
        }

        private static LogRatioContext? BuildContext(CompositionTable table, CompositionSchema schema, ClosureSettings settings)
        {
            var prepared = ClosurePreprocessor.Prepare(table, schema, settings);
            return prepared.Count < ClosureLimits.MinSamples ? null : new LogRatioContext(prepared);
        }

        /// <summary>预处理之后的共用数据（零值 / 闭合 / 对数、变异矩阵、原始相关矩阵）；设置无效或无数据时为 null。</summary>
        public LogRatioContext? Context
        {
            get
            {
                if (Table == null) return null;
                string key = BaseKey;
                if (_contextCache is { } c && c.Key == key) return c.Context;
                if (Problem != null) return null;
                var ctx = BuildContext(Table, Schema, Settings);
                if (ctx != null) _contextCache = (key, ctx);
                return ctx;
            }
        }

        public ClosureOutcome Outcome
        {
            get
            {
                var ctx = Context;
                if (ctx == null) return new ClosureOutcome(null, Problem);
                string key = OutcomeKey;
                if (_outcomeCache is { } c && c.Key == key) return c.Outcome;

                var outcome = CalculateOutcome(ctx, Tool, _denominator, Settings.LogName, _sbpMode, _customSbp);
                _outcomeCache = (key, outcome);
                return outcome;
            }
        }

        private static ClosureOutcome CalculateOutcome(LogRatioContext context, ClosureTool tool, int? denominator,
            string logName, SbpMode mode, int[][]? customSbp)
        {
            if (tool == ClosureTool.Clr) return new ClosureOutcome(LogRatioTransforms.Clr(context), null);
            if (tool == ClosureTool.Alr) return new ClosureOutcome(LogRatioTransforms.Alr(context, denominator, logName), null);

            var sbp = BuildSbp(context, mode, customSbp);
            int partCount = context.Prepared.PartCount;
            var error = DescribePartitionProblem(LogRatioTransforms.ValidateSbp(sbp, partCount), partCount);
            return error == null
                ? new ClosureOutcome(LogRatioTransforms.Ilr(context, sbp), null)
                : new ClosureOutcome(null, error);
        }

        public LogRatioResult? Result => IsCalculated ? Outcome.Result : null;

        public ClrResult? ClrResult => Result as ClrResult;
        public AlrResult? AlrResult => Result as AlrResult;
        public IlrResult? IlrResult => Result as IlrResult;

        /// <summary>ALR 评估（分母步骤用），不依赖于“已计算”。</summary>
        public AlrResult? AlrPreview => Tool == ClosureTool.Alr && Context != null ? Outcome.Result as AlrResult : null;

        // ------------------------------------------------------------------ 结果页

        private int _pcAxesIndex;
        private bool _showArrows = true;
        private int _alrXIndex;
        private int _alrYIndex = 1;

        public int PcAxesIndex
        {
            get => _pcAxesIndex;
            set { if (value >= 0 && value != _pcAxesIndex) { _pcAxesIndex = value; RaiseChartChanged(); } }
        }

        public bool ShowArrows
        {
            get => _showArrows;
            set { if (value != _showArrows) { _showArrows = value; RaiseChartChanged(); } }
        }

        public int AlrXIndex
        {
            get => _alrXIndex;
            set { if (value >= 0 && value != _alrXIndex) { _alrXIndex = value; RaiseChartChanged(); } }
        }

        public int AlrYIndex
        {
            get => _alrYIndex;
            set { if (value >= 0 && value != _alrYIndex) { _alrYIndex = value; RaiseChartChanged(); } }
        }

        public IReadOnlyList<string> PcAxesOptions { get; } = ["PC1–PC2", "PC1–PC3", "PC2–PC3"];

        /// <summary>ALR 散点图坐标轴可选项（各个 ALR 坐标）。</summary>
        public IReadOnlyList<string> AlrAxisOptions => AlrResult?.CoordinateNames ?? [];

        private void RaiseChartChanged() => Changed?.Invoke(this, EventArgs.Empty);

        public ClosureTool? ToolForChart => Tool;

        public string Chart1Title => Tool switch
        {
            ClosureTool.Clr => GeoText.T("gchem_chart_clr_biplot", "CLR biplot"),
            ClosureTool.Alr => GeoText.T("gchem_chart_alr_scatter", "ALR coordinate scatter"),
            _ => GeoText.T("gchem_chart_ilr_tree", "Balance tree (SBP)"),
        };

        public string Chart2Title => Tool switch
        {
            ClosureTool.Clr => GeoText.T("gchem_chart_corr_clr", "Correlation matrix: raw vs CLR"),
            ClosureTool.Alr => GeoText.T("gchem_chart_corr_alr", "Correlation matrix: raw vs ALR"),
            _ => GeoText.T("gchem_chart_ilr_box", "Balance distribution by group"),
        };

        public string Chart1Hint => IsIlr ? GeoText.T("gchem_chart_tree_hint", "μ is the sample mean of that balance") : "";

        /// <summary>ILR 的平衡树预览（分区步骤用，不依赖“已计算”）。</summary>
        public IlrResult? IlrPreview => Tool == ClosureTool.Ilr && Context != null ? Outcome.Result as IlrResult : null;

        public string DenominatorInfo
        {
            get
            {
                var a = AlrPreview;
                if (a == null) return "";
                return a.Denominator == a.BestDenominator
                    ? GeoText.F("gchem_den_is_best", "The current denominator {0} has the smallest total variance (best).", a.PartNames[a.Denominator])
                    : GeoText.F("gchem_den_not_best", "Current denominator: {0}. The smallest total variance is {1}.", a.PartNames[a.Denominator], a.PartNames[a.BestDenominator]);
            }
        }

        public bool DenominatorIsBest => AlrPreview is { } a && a.Denominator == a.BestDenominator;

        public string DenominatorFooter => AlrPreview is { } a ? GeoText.F("gchem_den_label", "denominator {0}", a.PartNames[a.Denominator]) + " · " + ParameterText : ParameterText;

        public string PartitionFooter => (PartitionProblemText == null ? "✓ " + GeoText.T("gchem_sbp_valid_short", "Valid sequential binary partition") + " · " : "") + ParameterText;

        public string ResultSummary => Result == null ? "" : $"{Result.Count} × {Result.Dimension}" + (IsClr ? ", Σ = 0" : "");

        public string ResultTitle => GeoText.F("gchem_result_table_title", "{0} coordinates", ToolShort);

        /// <summary>结果页参数条：预处理参数 + 工具特有设置。</summary>
        public string ResultParameterText
        {
            get
            {
                string text = ParameterText;
                if (Result is AlrResult a) text += " · " + GeoText.F("gchem_den_label", "denominator {0}", a.PartNames[a.Denominator]);
                else if (Result is IlrResult) text += " · " + BasisName;
                return text;
            }
        }

        // ------------------------------------------------------------------ 导出

        public IReadOnlyList<ClosureExportItem> CreateExportItems() => Tool switch
        {
            ClosureTool.Clr =>
            [
                Single(GeoText.T("gchem_exp_clr_coords", "CLR coordinate table"), "coords", "CSV"),
                Graphic(GeoText.T("gchem_exp_clr_chart", "CLR biplot"), "chart", "chart_svg"),
                Graphic(GeoText.T("gchem_exp_corr_chart", "Correlation matrices (raw / after)"), "corr_chart", "corr_chart_svg"),
                Single(GeoText.T("gchem_exp_corr", "Correlation data"), "corr", "CSV"),
                Single(GeoText.T("gchem_exp_params", "Parameter record"), "params", "JSON", false),
            ],
            ClosureTool.Alr =>
            [
                Single(GeoText.T("gchem_exp_alr_coords", "ALR coordinate table"), "coords", "CSV"),
                Single(GeoText.T("gchem_exp_alr_den", "Denominator evaluation"), "den", "CSV"),
                Graphic(GeoText.T("gchem_exp_alr_chart", "Coordinate scatter plot"), "chart", "chart_svg"),
                Graphic(GeoText.T("gchem_exp_corr_chart", "Correlation matrices (raw / after)"), "corr_chart", "corr_chart_svg"),
                Single(GeoText.T("gchem_exp_corr", "Correlation data"), "corr", "CSV"),
                Single(GeoText.T("gchem_exp_params", "Parameter record"), "params", "JSON", false),
            ],
            _ =>
            [
                Single(GeoText.T("gchem_exp_ilr_coords", "ILR balance table"), "coords", "CSV"),
                Single(GeoText.T("gchem_exp_ilr_sbp", "SBP matrix and orthonormal basis ψ"), "sbp", "CSV"),
                Graphic(GeoText.T("gchem_exp_ilr_chart", "Balance tree"), "chart", "chart_svg"),
                Graphic(GeoText.T("gchem_exp_ilr_boxes", "Balance distribution by group"), "boxes_chart", "boxes_chart_svg"),
                Graphic(GeoText.T("gchem_exp_corr_chart", "Correlation matrices (raw / after)"), "corr_chart", "corr_chart_svg"),
                Single(GeoText.T("gchem_exp_corr", "Correlation data"), "corr", "CSV"),
                Single(GeoText.T("gchem_exp_params", "Parameter record"), "params", "JSON", false),
            ],
        };

        /// <summary>只有一种格式的导出项。</summary>
        private static ClosureExportItem Single(string title, string key, string format, bool selected = true)
            => new(title, selected, new ClosureExportOutput(key, format));

        /// <summary>图表项：SVG 与 PNG 捆绑在同一行，勾选一次即同时导出两种格式。</summary>
        private static ClosureExportItem Graphic(string title, string pngKey, string svgKey)
            => new(title, true, new ClosureExportOutput(svgKey, "SVG"), new ClosureExportOutput(pngKey, "PNG"));

        public string DefaultExportPrefix => $"closure_{Kind.ToString().ToLowerInvariant()}_{Tool.ToString().ToLowerInvariant()}";

        /// <summary>某个导出项的文件名后缀（接在文件名前缀之后）；导出窗口的文件预览与实际写出共用它。</summary>
        public string ExportFileSuffix(string key) => key switch
        {
            "coords" => $"_{Tool.ToString().ToLowerInvariant()}_coordinates.csv",
            "corr" => "_correlation.csv",
            "corr_chart" => "_correlation.png",
            "corr_chart_svg" => "_correlation.svg",
            "den" => "_denominator_evaluation.csv",
            "sbp" => "_sbp_psi.csv",
            "chart" => $"_{(IsClr ? "biplot" : IsAlr ? "scatter" : "balance_tree")}.png",
            "chart_svg" => $"_{(IsClr ? "biplot" : IsAlr ? "scatter" : "balance_tree")}.svg",
            "boxes_chart" => "_balance_distribution.png",
            "boxes_chart_svg" => "_balance_distribution.svg",
            "params" => "_parameters.json",
            _ => string.Empty,
        };

        /// <summary>按所选项写出文件，返回写出的文件路径。</summary>
        public async Task<IReadOnlyList<string>> ExportAsync(IEnumerable<string> keys, string directory, string prefix)
        {
            var r = Result ?? throw new InvalidOperationException("No result.");
            var table = Table!;
            Directory.CreateDirectory(directory);
            var written = new List<string>();
            var utf8Bom = new UTF8Encoding(true);
            string categoryHeader = GeoText.T("table_col_category", "Group");
            string sampleHeader = GeoText.T("gchem_col_sample", "Sample");

            foreach (string key in keys)
            {
                string path;
                switch (key)
                {
                    case "coords":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        await File.WriteAllTextAsync(path, ClosureExport.CoordinatesCsv(r, table, categoryHeader, sampleHeader), utf8Bom);
                        break;
                    case "corr":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        await File.WriteAllTextAsync(path, ClosureExport.CorrelationCsv(r, GeoText.T("gchem_corr_raw", "Raw (closed)"), GeoText.F("gchem_corr_after", "After {0}", ToolShort)), utf8Bom);
                        break;
                    case "den" when r is AlrResult a:
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        await File.WriteAllTextAsync(path, ClosureExport.DenominatorCsv(a, GeoText.T("gchem_col_part", "Part"), GeoText.T("gchem_col_total_variance", "Total log-ratio variance"), GeoText.T("gchem_col_best", "Best"), GeoText.T("gchem_col_selected", "Selected")), utf8Bom);
                        break;
                    case "sbp" when r is IlrResult i:
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        await File.WriteAllTextAsync(path, ClosureExport.SbpCsv(i, GeoText.T("gchem_sbp_matrix", "SBP matrix"), GeoText.T("gchem_psi_basis", "Orthonormal basis ψ")), utf8Bom);
                        break;
                    case "chart":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (PrimaryChartSaver?.Invoke(path) != true) continue;
                        break;
                    case "chart_svg":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (ChartSavers.TryGetValue("chart_svg", out var chartSvgSaver) && chartSvgSaver?.Invoke(path) == true) { }
                        else continue;
                        break;
                    case "corr_chart":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (ChartSavers.TryGetValue("corr_chart", out var corrSaver) && corrSaver?.Invoke(path) == true) { }
                        else continue;
                        break;
                    case "corr_chart_svg":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (ChartSavers.TryGetValue("corr_chart_svg", out var corrSvgSaver) && corrSvgSaver?.Invoke(path) == true) { }
                        else continue;
                        break;
                    case "boxes_chart":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (ChartSavers.TryGetValue("boxes_chart", out var boxesSaver) && boxesSaver?.Invoke(path) == true) { }
                        else continue;
                        break;
                    case "boxes_chart_svg":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        if (ChartSavers.TryGetValue("boxes_chart_svg", out var boxesSvgSaver) && boxesSvgSaver?.Invoke(path) == true) { }
                        else continue;
                        break;
                    case "params":
                        path = Path.Combine(directory, prefix + ExportFileSuffix(key));
                        await File.WriteAllTextAsync(path, ClosureExport.ParametersJson(Tool, Kind, Schema, Settings, r, IsIlr ? BasisName : null), new UTF8Encoding(false));
                        break;
                    default:
                        continue;
                }
                written.Add(path);
            }
            return written;
        }

        // ------------------------------------------------------------------ 通知

        private void NotifyAll()
        {
            OnPropertyChanged(string.Empty);
            foreach (var item in KindItems) item.Refresh();
            // 切换主量 / 微量或语言后，下拉框的选项列表是新实例，ComboBox 会先清掉选中项；
            // 列表更新完成后再单独通知一次选中序号，默认值（如 κ）才会重新显示。
            OnPropertyChanged(nameof(ZeroIndex));
            OnPropertyChanged(nameof(KappaIndex));
            OnPropertyChanged(nameof(LogBaseIndex));
            OnPropertyChanged(nameof(SbpModeIndex));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>“选择元素”弹窗里主量 / 微量分段控件的一项。</summary>
    public sealed class ClosureKindItem : ObservableObject
    {
        private readonly ClosureWorkbenchViewModel _owner;
        private readonly CompositionKind _kind;

        public ClosureKindItem(ClosureWorkbenchViewModel owner, CompositionKind kind)
        {
            _owner = owner;
            _kind = kind;
        }

        public string Label => _owner.KindLabel(_kind);

        public string CountText
        {
            get
            {
                var list = _owner.ElementsOf(_kind);
                return $"{list.SelectedCount}/{list.TotalCount}";
            }
        }

        public void Refresh() => OnPropertyChanged(string.Empty);
    }

    /// <summary>导出对话框里的一项。</summary>
    public sealed partial class ClosureExportItem : ObservableObject
    {
        public ClosureExportItem(string title, bool selected, params ClosureExportOutput[] outputs)
        {
            Title = title;
            Outputs = outputs;
            _isSelected = selected;
        }

        public string Title { get; }

        /// <summary>该项会写出的文件（一个或多个格式）。</summary>
        public IReadOnlyList<ClosureExportOutput> Outputs { get; }

        [ObservableProperty]
        private bool _isSelected;
    }

    /// <summary>导出项的一种输出：对应的导出键与格式标签。</summary>
    public sealed record ClosureExportOutput(string Key, string Format);
}
