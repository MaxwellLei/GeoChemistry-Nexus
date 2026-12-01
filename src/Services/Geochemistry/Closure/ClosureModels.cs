using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>成分数据的两种固定输入：主量（wt%）与微量（ppm）。</summary>
public enum CompositionKind { Major, Trace }

/// <summary>闭合效应校正的三个工具。</summary>
public enum ClosureTool { Clr, Alr, Ilr }

/// <summary>零值（低于检出限）的处理方式。</summary>
public enum ZeroHandling
{
    /// <summary>乘法替换：零值用 δ 代替，其余成分按比例缩小，成分之间的比值不变。</summary>
    MultiplicativeReplacement,
    /// <summary>删除含零值的样品。</summary>
    DropSamples,
    /// <summary>不处理（含零值时无法计算）。</summary>
    None,
}

/// <summary>对数底。</summary>
public enum LogBase { E, Two, Ten }

/// <summary>一个成分（列）及其示例数据生成参数；<paramref name="Group"/> 是“选择元素”弹窗里的分组编号（Major / Tm / Lile / Hfse / Lree / Mree / Hree / Other）。</summary>
public sealed record CompositionPart(string Symbol, double Low, double High, double LogSd, string Group = "");

/// <summary>固定列的输入表结构：样品、分组、各成分。</summary>
public sealed class CompositionSchema
{
    private CompositionSchema(CompositionKind kind, string unit, double kappa, double detectionLimit, double zeroBelow,
        double[] kappaOptions, CompositionPart[] parts)
    {
        Kind = kind;
        Unit = unit;
        DefaultKappa = kappa;
        DefaultDetectionLimit = detectionLimit;
        ZeroBelow = zeroBelow;
        KappaOptions = kappaOptions;
        Parts = parts;
    }

    public CompositionKind Kind { get; }
    public string Unit { get; }
    public double DefaultKappa { get; }
    public double DefaultDetectionLimit { get; }
    /// <summary>示例数据中低于该值的数按零处理（模拟低于检出限）。</summary>
    public double ZeroBelow { get; }
    public IReadOnlyList<double> KappaOptions { get; }
    public IReadOnlyList<CompositionPart> Parts { get; }
    public int PartCount => Parts.Count;
    /// <summary>输入表总列数：样品 + 分组 + 各成分。</summary>
    public int ColumnCount => Parts.Count + 2;

    /// <summary>“选择元素”弹窗里各类别的分组顺序。</summary>
    public IReadOnlyList<string> GroupOrder => Kind == CompositionKind.Major
        ? ["Major"]
        : ["Tm", "Lile", "Hfse", "Lree", "Mree", "Hree", "Other"];

    /// <summary>只保留指定序号的成分（保持原顺序），其余设置不变；用于“选择元素”之后参与计算的子集。</summary>
    public CompositionSchema Subset(IReadOnlyList<int> indices) =>
        new(Kind, Unit, DefaultKappa, DefaultDetectionLimit, ZeroBelow, KappaOptions.ToArray(), indices.Select(i => Parts[i]).ToArray());

    public static CompositionSchema Major { get; } = new(CompositionKind.Major, "wt%", 100, 0.02, 0.02, [100, 1],
    [
        new("SiO₂", 48, 74, .06, "Major"), new("TiO₂", 1.6, .2, .1, "Major"), new("Al₂O₃", 15, 13.5, .05, "Major"), new("TFe₂O₃", 11, 1.8, .1, "Major"),
        new("MgO", 8, .3, .12, "Major"), new("CaO", 10, 1, .1, "Major"), new("Na₂O", 2.6, 3.6, .08, "Major"), new("K₂O", .7, 4.6, .12, "Major"), new("P₂O₅", .25, .012, .45, "Major"),
    ]);

    /// <summary>常见的全套 ICP-MS 微量元素（36 项）：过渡金属、大离子亲石、高场强元素与全部稀土。</summary>
    public static CompositionSchema Trace { get; } = new(CompositionKind.Trace, "ppm", 1e6, 0.2, 0.2, [1e6, 100, 1],
    [
        new("Li", 8, 40, .3, "Lile"), new("Be", .8, 3.5, .3, "Other"), new("Sc", 38, 6, .25, "Tm"), new("V", 280, 25, .3, "Tm"), new("Cr", 180, 12, .5, "Tm"),
        new("Co", 45, 4, .3, "Tm"), new("Ni", 90, 6, .5, "Tm"), new("Cu", 90, 12, .5, "Tm"), new("Zn", 95, 55, .3, "Tm"), new("Ga", 18, 20, .15, "Other"),
        new("Rb", 40, 250, .2, "Lile"), new("Sr", 600, 90, .25, "Lile"), new("Y", 14, 38, .25, "Hfse"), new("Zr", 90, 200, .2, "Hfse"), new("Nb", 6, 28, .25, "Hfse"),
        new("Cs", 1.5, 12, .4, "Lile"), new("Ba", 800, 700, .3, "Lile"), new("La", 10, 55, .25, "Lree"), new("Ce", 22, 110, .25, "Lree"), new("Pr", 3, 12, .25, "Lree"),
        new("Nd", 13, 42, .25, "Lree"), new("Sm", 3.2, 7.5, .22, "Mree"), new("Eu", 1.1, 1, .2, "Mree"), new("Gd", 3.4, 6.5, .22, "Mree"), new("Tb", .55, 1, .22, "Mree"),
        new("Dy", 3.3, 6, .22, "Mree"), new("Ho", .7, 1.2, .22, "Hree"), new("Er", 1.9, 3.4, .22, "Hree"), new("Tm", .26, .5, .22, "Hree"), new("Yb", 1.2, 3.6, .22, "Hree"),
        new("Lu", .18, .5, .22, "Hree"), new("Hf", 2.5, 6, .2, "Hfse"), new("Ta", .4, 2.2, .3, "Hfse"), new("Pb", 6, 30, .3, "Lile"), new("Th", 1, 28, .3, "Hfse"),
        new("U", .4, 6, .4, "Hfse"),
    ]);
    public static CompositionSchema Get(CompositionKind kind) => kind == CompositionKind.Major ? Major : Trace;
}

/// <summary>分组；颜色用于图中的点与分组箱线图。</summary>
public sealed record CompositionGroup(string Name, string ColorHex);

/// <summary>分组调色板（最多 6 组）。</summary>
public static class ClosurePalette
{
    public const int MaxGroups = 6;
    public static readonly string[] Group = ["#2A9D8F", "#E0892B", "#B2182B", "#3C4A98", "#7A5BD0", "#6B7280"];
}

/// <summary>粘贴 / 示例得到的输入表：行优先存储，零值为 0。</summary>
public sealed class CompositionTable
{
    public CompositionTable(int partCount, double[] values, string[] sampleNames, int[] groupIndex, IReadOnlyList<CompositionGroup> groups, long version)
    {
        PartCount = partCount;
        Values = values;
        SampleNames = sampleNames;
        GroupIndex = groupIndex;
        Groups = groups;
        Version = version;
        Count = sampleNames.Length;
    }

    public int Count { get; }
    public int PartCount { get; }
    public double[] Values { get; }
    public string[] SampleNames { get; }
    public int[] GroupIndex { get; }
    public IReadOnlyList<CompositionGroup> Groups { get; }
    /// <summary>每次数据变化递增，用于结果缓存。</summary>
    public long Version { get; }

    public double this[int row, int part] => Values[row * PartCount + part];

    /// <summary>只保留指定序号的成分列（“选择元素”之后参与计算的数据），样品与分组不变。</summary>
    public CompositionTable SelectParts(IReadOnlyList<int> parts, long version)
    {
        var values = new double[Count * parts.Count];
        for (int i = 0; i < Count; i++)
            for (int k = 0; k < parts.Count; k++)
                values[i * parts.Count + k] = Values[i * PartCount + parts[k]];
        return new CompositionTable(parts.Count, values, SampleNames, GroupIndex, Groups, version);
    }

    /// <summary>各成分的零值个数、有零值的样品数。</summary>
    public ZeroSummary CountZeros(CompositionSchema schema)
    {
        var perPart = new int[PartCount];
        int total = 0, rowsWith = 0;
        for (int i = 0; i < Count; i++)
        {
            bool any = false;
            for (int j = 0; j < PartCount; j++)
            {
                if (Values[i * PartCount + j] > 0) continue;
                perPart[j]++;
                total++;
                any = true;
            }
            if (any) rowsWith++;
        }
        string text = string.Join(", ", Enumerable.Range(0, PartCount).Where(j => perPart[j] > 0).Select(j => $"{schema.Parts[j].Symbol} {perPart[j]}"));
        return new ZeroSummary(perPart, total, rowsWith, text);
    }
}

public sealed record ZeroSummary(int[] PerPart, int Total, int RowsWith, string Text);

/// <summary>预处理设置（主量与微量各一份）。</summary>
public sealed class ClosureSettings
{
    public ZeroHandling Zero { get; set; } = ZeroHandling.MultiplicativeReplacement;
    public double DetectionLimit { get; set; }
    /// <summary>替换比例（%），δ = 比例 × 检出限。</summary>
    public double ReplaceFraction { get; set; } = 65;
    public bool Reclose { get; set; } = true;
    public double Kappa { get; set; }
    public LogBase Base { get; set; } = LogBase.E;

    public static ClosureSettings CreateFor(CompositionSchema schema) => new()
    {
        DetectionLimit = schema.DefaultDetectionLimit,
        Kappa = schema.DefaultKappa,
    };

    public ClosureSettings Clone() => (ClosureSettings)MemberwiseClone();

    public string CacheKey => $"{Zero}|{DetectionLimit:R}|{ReplaceFraction:R}|{Reclose}|{Kappa:R}|{Base}";

    /// <summary>替换值 δ。</summary>
    public double Delta => ReplaceFraction / 100 * DetectionLimit;

    /// <summary>自然对数换算到所选底的系数。</summary>
    public double LogFactor => Base switch { LogBase.E => 1, LogBase.Two => 1 / Math.Log(2), _ => 1 / Math.Log(10) };

    public string LogName => Base switch { LogBase.E => "ln", LogBase.Two => "log₂", _ => "log₁₀" };

    /// <summary>设置与数据不相容时返回原因键，否则返回 null。</summary>
    public ClosureProblem? Validate(CompositionTable? table, CompositionSchema schema)
    {
        if (table == null) return null;
        var zeros = table.CountZeros(schema);
        if (zeros.Total > 0 && Zero == ZeroHandling.None)
            return new ClosureProblem(ClosureProblemKind.ZerosNotHandled, zeros.Total, zeros.Text);
        if (Zero == ZeroHandling.MultiplicativeReplacement && !(DetectionLimit > 0))
            return new ClosureProblem(ClosureProblemKind.BadDetectionLimit, 0, "");
        if (zeros.Total > 0 && Zero == ZeroHandling.DropSamples && table.Count - zeros.RowsWith < ClosureLimits.MinSamples)
            return new ClosureProblem(ClosureProblemKind.TooFewAfterDrop, table.Count - zeros.RowsWith, "");
        return null;
    }
}

public static class ClosureLimits
{
    public const int MinSamples = 10;
}

public enum ClosureProblemKind { ZerosNotHandled, BadDetectionLimit, TooFewAfterDrop }

public sealed record ClosureProblem(ClosureProblemKind Kind, int Number, string Text);

/// <summary>预处理（零值 → 重新闭合 → 对数）之后的数据。</summary>
public sealed class PreparedData
{
    public required int PartCount { get; init; }
    public required int Count { get; init; }
    /// <summary>保留下来的样品在输入表中的行号。</summary>
    public required int[] Rows { get; init; }
    /// <summary>处理后的成分（闭合后），行优先。</summary>
    public required double[] X { get; init; }
    /// <summary>对数值（已按所选底换算），行优先。</summary>
    public required double[] L { get; init; }
    public required int Replaced { get; init; }
    public required int Dropped { get; init; }
    public required string[] Names { get; init; }
}
