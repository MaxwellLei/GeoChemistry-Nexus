using System.Collections.Generic;
using System.Linq;
using GeoChemistryNexus.Services.Geochemistry.Closure;

namespace GeoChemistryNexus.Services.Geochemistry;

public sealed record DocTable(string[] Head, string[][] Rows);

/// <summary>说明文档中的一个附加章节：编号条目或表格二选一。</summary>
public sealed record DocBlock(string Title, string[]? Items = null, DocTable? Table = null);

/// <summary>工具说明文档：简介、原理、适用场景、输入、参数、输出、说明、文献。</summary>
public sealed class ToolDocument
{
    /// <summary>对应的地球化学工具；标准矿物计算等没有示意图的文档为 null。</summary>
    public GeochemistryTool? Tool { get; init; }
    /// <summary>原理之后、适用场景之前的附加章节（如计算流程、标准矿物）。</summary>
    public required string Title { get; init; }
    public required string Subtitle { get; init; }
    public string Summary { get; init; } = "";
    public string FigureCaption { get; init; } = "";
    public string Formula { get; init; } = "";
    public string Explanation { get; init; } = "";
    public string[] Scenes { get; init; } = [];
    /// <summary>适用场景之后、输入之前的附加章节。</summary>
    public DocBlock[] ExtraBlocks { get; init; } = [];
    public DocTable? Inputs { get; init; }
    public DocTable? Parameters { get; init; }
    public DocTable? Outputs { get; init; }
    public string[] Notes { get; init; } = [];
    public string Reference { get; init; } = "";
    /// <summary>尚未实现的工具只显示这段提示。</summary>
    public string? PlaceholderNotice { get; init; }
}

/// <summary>三个闭合效应校正工具的说明文档（中英文）。</summary>
public static class ClosureDocuments
{
    private static string L(string zh, string en) => GeoText.Pick(zh, en);

    public static ToolDocument Get(GeochemistryTool tool)
    {
        var info = GeochemistryCatalog.Get(tool);
        if (!info.IsAvailable) return Placeholder(info);
        return tool switch
        {
            GeochemistryTool.Clr => Clr(info),
            GeochemistryTool.Alr => Alr(info),
            _ => Ilr(info),
        };
    }

    private static ToolDocument Placeholder(GeochemistryToolInfo info) => new()
    {
        Tool = info.Tool,
        Title = $"{info.Short} {info.Name}",
        Subtitle = info.Subtitle,
        PlaceholderNotice = GeoText.T("gchem_doc_placeholder", "This tool is not available yet. It will appear here in a later version."),
    };

    private static string[] Head(params string[] h) => h;

    private static DocTable Table(string[] head, params string[][] rows) => new(head, rows);

    private static readonly string[] AitchisonReference =
    [
        "Aitchison, J. (1982). The statistical analysis of compositional data. Journal of the Royal Statistical Society: Series B (Methodological), 44(2), 139–177.",
        "Aitchison, J. (1986). The Statistical Analysis of Compositional Data. London: Chapman & Hall.",
    ];

    private static string AitchisonRefText => string.Join("\n", AitchisonReference);

    // ---------------------------------------------------------------- 共用的输入 / 预处理表

    private static DocTable CommonInputs() => Table(
        Head(L("项目", "Item"), L("要求", "Requirement"), L("说明", "Notes")),
        [L("粘贴数据", "Pasted data"), L("从 Excel 复制后粘贴到输入表", "Copy from Excel and paste into the input table"),
            L("不读取文件；输入表的列已固定，有无表头行均可。主量表：分类、样品、SiO₂、TiO₂、Al₂O₃、TFe₂O₃、MgO、CaO、Na₂O、K₂O、P₂O₅（11 列）；微量表：分类、样品，以及 Li、Be、Sc、V、Cr、Co、Ni、Cu、Zn、Ga、Rb、Sr、Y、Zr、Nb、Cs、Ba、La～Lu（14 个稀土）、Hf、Ta、Pb、Th、U 共 36 个元素（38 列）",
              "No file is read. The columns of the input table are fixed, and a header row is optional. Major table: Category, Sample, SiO₂, TiO₂, Al₂O₃, TFe₂O₃, MgO, CaO, Na₂O, K₂O, P₂O₅ (11 columns). Trace table: Category, Sample, then 36 elements — Li, Be, Sc, V, Cr, Co, Ni, Cu, Zn, Ga, Rb, Sr, Y, Zr, Nb, Cs, Ba, La to Lu (14 REE), Hf, Ta, Pb, Th, U (38 columns).")],
        [L("主量 / 微量", "Major / trace"), "wt% / ppm",
            L("两张表在“数据”步骤顶部切换，各自保存数据与预处理设置，不混合；全部成分参与计算，空白或“<检出限”按零值处理",
              "The two tables are switched at the top of the Data step. Each keeps its own data and preprocessing settings; they are never mixed. All parts take part in the calculation, and blank cells or “<detection limit” are treated as zeros.")],
        [L("分类 / 样品", "Category / sample"), L("样品名必填，分类可空", "Sample name required, category optional"),
            L("分类只用于着色与分组箱线图，不参与计算（最多 6 个分类）", "Category only colours the points and groups the box plots; it does not enter the calculation (up to 6 categories).")],
        [L("零值与低于检出限", "Zeros and below detection"), L("需要处理", "Must be handled"),
            L("对数不能取零，在“预处理”里选择乘法替换或删除", "A logarithm cannot be taken of zero. Choose multiplicative replacement or removal in Preprocessing.")]);

    private static string[][] CommonParams() =>
    [
        [L("零值处理", "Zero handling"), L("乘法替换", "Multiplicative replacement"),
            L("零值用 δ = 替换比例 × 检出限 代替，其余成分按比例缩小，保持各成分之间的比值不变；也可删除含零样品",
              "Each zero is replaced by δ = replacement fraction × detection limit and the other parts are scaled down so their mutual ratios are unchanged. Samples with zeros can also be removed.")],
        [L("检出限 / 替换比例", "Detection limit / fraction"), L("0.02 wt%（微量 0.2 ppm） / 65%", "0.02 wt% (trace 0.2 ppm) / 65%"), L("乘法替换使用", "Used by multiplicative replacement")],
        [L("重新闭合 / κ", "Re-closure / κ"), L("开 / 100（微量 10⁶）", "On / 100 (trace 10⁶)"),
            L("把所选成分重新闭合到常数；对数比结果与 κ 无关，只影响“原始数据”的相关系数", "Re-closes the selected parts to a constant. Log-ratio results do not depend on κ; it only affects the correlation of the raw data.")],
        [L("对数底", "Logarithm base"), "e", L("e / 2 / 10，结果只差一个常数因子", "e / 2 / 10; results differ only by a constant factor")],
    ];

    private static DocTable Params(params string[][] extra) =>
        Table(Head(L("参数", "Parameter"), L("默认", "Default"), L("说明", "Notes")), CommonParams().Concat(extra).ToArray());

    // ---------------------------------------------------------------- CLR

    private static ToolDocument Clr(GeochemistryToolInfo info) => new()
    {
        Tool = info.Tool,
        Title = L("CLR 中心对数比变换", "CLR centered log-ratio transformation"),
        Subtitle = "Centered Log-Ratio transformation · Aitchison, 1982",
        Summary = L("中心对数比（CLR）用每个样品的几何平均数去除各成分，再取对数，得到与原成分一一对应、总和恒为 0 的实数向量。它解除了“各成分合计为常数”的约束，使相关分析、PCA、聚类等常规多元统计可以用在 wt%、ppm 这类闭合数据上。",
            "The centered log-ratio (CLR) divides each part of a sample by the sample's geometric mean and takes the logarithm. The result is a real vector that corresponds one-to-one with the parts and always sums to 0. It removes the constant-sum constraint, so ordinary multivariate statistics such as correlation, PCA and clustering can be used on closed data like wt% and ppm."),
        FigureCaption = L("示意：闭合成分（Σ=100）→ CLR（Σ=0）", "Sketch: closed composition (Σ = 100) → CLR (Σ = 0)"),
        Formula = "clr(x)ᵢ = ln( xᵢ / g(x) ),   g(x) = (x₁ · x₂ · … · x_D)^(1/D)   (Σ clr = 0)",
        Explanation = L("CLR 保留全部 D 个成分，可以解释为“某成分相对该样品几何平均的高低”。但 CLR 坐标之和恒为 0，协方差矩阵奇异（秩 D−1），不能直接用于需要求逆的方法（马氏距离、线性判别等）——这类方法请用 ILR。",
            "CLR keeps all D parts and can be read as “how high or low a part is relative to the sample's geometric mean”. The CLR coordinates always sum to 0, so the covariance matrix is singular (rank D−1) and cannot be used directly in methods that need an inverse (Mahalanobis distance, linear discriminant analysis, …). Use ILR for those."),
        Scenes =
        [
            L("对主量 / 微量元素数据做 PCA，用 CLR 双标图看样品与成分的关系", "Run PCA on major or trace element data and read the CLR biplot for the relation between samples and parts"),
            L("削弱闭合带来的虚假负相关后再做相关分析、聚类", "Weaken the spurious negative correlation caused by closure before correlation analysis or clustering"),
            L("作为 ILR 与其他多元统计的前处理", "Pre-processing for ILR and other multivariate statistics"),
        ],
        Inputs = CommonInputs(),
        Parameters = Params([L("主成分轴 / 载荷箭头", "PC axes / loading arrows"), L("PC1–PC2 / 开", "PC1–PC2 / on"), L("在结果页双标图上方切换，实时更新；点按分组着色", "Switched above the biplot on the result page and updated live; points are coloured by group")]),
        Outputs = Table(Head(L("内容", "Content"), L("形式", "Format"), L("说明", "Notes")),
            [L("CLR 坐标表", "CLR coordinate table"), "CSV", L("n 个样品 × D 个 CLR 值，附 Σ 检查列", "n samples × D CLR values with a Σ check column")],
            [L("CLR 双标图", "CLR biplot"), "PNG", L("样品得分 + 成分载荷", "Sample scores + part loadings")],
            [L("相关矩阵", "Correlation matrices"), "CSV", L("原始（闭合）与 CLR 之后的对比", "Raw (closed) versus after CLR")],
            [L("PCA 方差解释", "PCA explained variance"), L("数值", "Values"), "PC1 – PC3"]),
        Notes =
        [
            L("CLR 与闭合常数无关；重新闭合只影响“原始数据”的相关系数。", "CLR does not depend on the closure constant; re-closure only affects the correlation of the raw data."),
            L("CLR 坐标之和恒为 0，协方差矩阵奇异；需要求逆的方法请改用 ILR。", "CLR coordinates always sum to 0 and the covariance matrix is singular; use ILR for methods that need an inverse."),
            L("CLR 相关系数依赖所选成分子集，增删成分会改变结果，需结合变异矩阵等一起解释。", "CLR correlations depend on the chosen subset of parts; adding or removing parts changes them, so interpret them together with, for example, the variation matrix."),
            L("零值不是缺失值：替换只是权宜处理，零值占比较高（>10%）的成分建议剔除。", "A zero is not a missing value. Replacement is only a stop-gap; parts with a high share of zeros (> 10%) should be left out."),
        ],
        Reference = AitchisonRefText,
    };

    // ---------------------------------------------------------------- ALR

    private static ToolDocument Alr(GeochemistryToolInfo info) => new()
    {
        Tool = info.Tool,
        Title = L("ALR 加性对数比变换", "ALR additive log-ratio transformation"),
        Subtitle = "Additive Log-Ratio transformation · Aitchison, 1982",
        Summary = L("加性对数比（ALR）选定一个成分作分母，其余每个成分与它的比值取对数，得到 D−1 个自由坐标。含义直观，常用于“相对于某个稳定成分归一”的分析；但坐标不正交，结果依赖分母的选择。",
            "The additive log-ratio (ALR) takes one part as the denominator and the logarithm of every other part divided by it, giving D−1 free coordinates. The meaning is intuitive and it is often used to normalise to a stable part, but the coordinates are not orthogonal and the result depends on the denominator."),
        FigureCaption = L("示意：以最后一个成分为分母，得到 D−1 个对数比", "Sketch: the last part is the denominator, giving D−1 log-ratios"),
        Formula = "alrᵢ = ln( xᵢ / x_D ),   i = 1 … D−1",
        Explanation = L("分母应选在样品之间相对稳定、含量不太低且无零值的成分。软件给出“该成分作分母时全部对数比的总方差”作为稳定性评估（越小越稳定），默认自动选最小者，也可手选或在“分母”步骤的评估图中直接点击柱子。",
            "The denominator should be a part that is relatively stable between samples, not too low in content and free of zeros. The software gives the total variance of all log-ratios when that part is the denominator as a stability score (smaller is more stable). The smallest is chosen by default; you can also pick one or click a bar in the evaluation chart of the Denominator step."),
        Scenes =
        [
            L("需要保留“元素 / 分母”直观含义时（如以某惰性成分归一）", "When the intuitive “element / denominator” meaning matters (for example normalising to an inert part)"),
            L("作为回归、多元统计的快速变换（注意不正交）", "A quick transformation for regression and multivariate statistics (mind that it is not orthogonal)"),
            L("在选分母之前评估各成分的稳定性", "Assessing the stability of each part before choosing a denominator"),
        ],
        Inputs = CommonInputs(),
        Parameters = Params(
            [L("分母成分", "Denominator part"), L("自动", "Auto"), L("按对数比总方差最小自动选择；也可手选，或在评估图里点击柱子", "Chosen automatically by the smallest total log-ratio variance; can be set by hand or by clicking a bar in the evaluation chart")],
            [L("散点 X / Y 轴", "Scatter X / Y axes"), L("前两个坐标", "First two coordinates"), L("在结果页散点图上方任选两个 ALR 坐标", "Any two ALR coordinates, chosen above the scatter plot on the result page")]),
        Outputs = Table(Head(L("内容", "Content"), L("形式", "Format"), L("说明", "Notes")),
            [L("ALR 坐标表", "ALR coordinate table"), "CSV", L("n 个样品 × (D−1) 个对数比", "n samples × (D−1) log-ratios")],
            [L("分母评估表", "Denominator evaluation"), "CSV", L("每个成分作分母时的对数比总方差", "Total log-ratio variance for each part as denominator")],
            [L("坐标散点图", "Coordinate scatter plot"), "PNG", L("按分组着色", "Coloured by group")],
            [L("相关矩阵", "Correlation matrices"), L("数值", "Values"), L("平均 r 与负相关占比", "Mean r and share of negative correlations")]),
        Notes =
        [
            L("ALR 坐标不是等距的：欧氏距离、PCA 的结果依赖分母；需要距离的方法请改用 ILR 或 CLR。", "ALR coordinates are not isometric: Euclidean distances and PCA results depend on the denominator. Use ILR or CLR for methods that need distances."),
            L("分母不能含零值；请先处理零值。", "The denominator cannot contain zeros; handle the zeros first."),
            L("任意两个对数比 ln(xᵢ/xⱼ) 都可以由 ALR 坐标相减得到，换分母不会丢失信息，只是改变坐标轴。", "Any log-ratio ln(xᵢ/xⱼ) can be obtained by subtracting ALR coordinates, so changing the denominator loses no information; it only changes the axes."),
        ],
        Reference = AitchisonRefText,
    };

    // ---------------------------------------------------------------- ILR

    private static ToolDocument Ilr(GeochemistryToolInfo info) => new()
    {
        Tool = info.Tool,
        Title = L("ILR 等距对数比变换", "ILR isometric log-ratio transformation"),
        Subtitle = "Isometric Log-Ratio transformation · Egozcue et al., 2003",
        Summary = L("等距对数比（ILR）用一组标准正交基把成分数据映射到 D−1 维实空间：既消除常数和约束，又保持距离（等距）。常用“序贯二分划分（SBP）”定义这组基，每个 ILR 坐标称为一个“平衡”，表示两组成分几何平均之比。",
            "The isometric log-ratio (ILR) maps compositional data to a (D−1)-dimensional real space with an orthonormal basis: it removes the constant-sum constraint and preserves distances. The basis is usually defined by a sequential binary partition (SBP). Each ILR coordinate is called a balance and expresses the ratio between the geometric means of two groups of parts."),
        FigureCaption = L("示意：5 个成分经 4 次二分得到 B1 – B4", "Sketch: five parts and four binary splits give B1 – B4"),
        Formula = "bₖ = √( r·s / (r+s) ) · ln( g(x₊) / g(x₋) ),   r, s = number of parts in the + / − group",
        Explanation = L("平衡值 > 0 表示正组相对负组富集。软件默认按“成分之间对数比的变异度”做层次聚类，自动生成 SBP；也可以选 Pivot 坐标，或在“分区”步骤里手工编辑矩阵。",
            "A balance > 0 means the + group is enriched relative to the − group. By default the software clusters the parts hierarchically by the variation of their log-ratios and builds the SBP automatically. You can also choose pivot coordinates or edit the matrix by hand in the Partition step."),
        Scenes =
        [
            L("需要欧氏距离、线性回归、判别分析等标准多元统计的成分数据", "Compositional data that need standard multivariate statistics such as Euclidean distance, linear regression or discriminant analysis"),
            L("用平衡解释地质过程（如“长英质成分 vs 镁铁质成分”）", "Explaining geological processes with balances (for example felsic versus mafic parts)"),
            L("比较不同分组的平衡分布", "Comparing the distribution of balances between groups"),
        ],
        Inputs = CommonInputs(),
        Parameters = Params(
            [L("基的类型", "Basis type"), L("变异矩阵聚类树", "Variation-matrix cluster tree"), L("聚类树：按对数比变异度自动二分；Pivot：按列顺序逐个分离；自定义：手工编辑 SBP", "Cluster tree: automatic split by log-ratio variation; Pivot: separate parts one by one in column order; Custom: edit the SBP by hand")],
            [L("SBP 编辑", "SBP editing"), "—", L("矩阵单元在 + / − / · 间切换，实时校验是否为合法的序贯二分", "Matrix cells cycle between + / − / ·, and the partition is validated live")]),
        Outputs = Table(Head(L("内容", "Content"), L("形式", "Format"), L("说明", "Notes")),
            [L("ILR 平衡坐标表", "ILR balance table"), "CSV", L("n 个样品 × (D−1) 个平衡", "n samples × (D−1) balances")],
            [L("SBP 矩阵与正交基 ψ", "SBP matrix and orthonormal basis ψ"), "CSV", L("每个平衡的符号与系数", "Signs and coefficients of each balance")],
            [L("平衡树", "Balance tree"), "PNG", L("带平衡均值", "With the mean of each balance")],
            [L("平衡值分布", "Balance distribution"), L("图", "Chart"), L("按分组的箱线图", "Box plots by group")]),
        Notes =
        [
            L("SBP 必须是合法的序贯二分：第一个平衡含全部成分，之后每个平衡只能拆分前面已有的某一组。", "The SBP must be a valid sequential binary partition: the first balance contains all parts, and every later balance may only split a group that already exists."),
            L("不同 SBP 得到的坐标彼此是正交旋转，欧氏距离与总方差不变。", "Coordinates from different SBPs are orthogonal rotations of each other; Euclidean distances and total variance are unchanged."),
            L("平衡的符号取决于“正组 / 负组”的定义，解释时请对照 SBP 矩阵。", "The sign of a balance depends on which group is + and which is −; check the SBP matrix when interpreting."),
            L("ILR 坐标不再对应单个成分，解释要依赖 SBP。", "An ILR coordinate no longer corresponds to a single part; the interpretation depends on the SBP."),
        ],
        Reference = "Egozcue, J. J., Pawlowsky-Glahn, V., Mateu-Figueras, G., & Barceló-Vidal, C. (2003). Isometric logratio transformations for compositional data analysis. Mathematical Geology, 35(3), 279–300.\nEgozcue, J. J., & Pawlowsky-Glahn, V. (2005). Groups of parts and their balances in compositional data analysis. Mathematical Geology, 37(7), 795–828.",
    };
}
