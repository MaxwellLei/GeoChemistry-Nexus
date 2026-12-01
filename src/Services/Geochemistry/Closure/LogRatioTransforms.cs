using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>三种对数比变换共有的结果。</summary>
public abstract class LogRatioResult
{
    public required PreparedData Prepared { get; init; }
    /// <summary>输出坐标的个数（CLR 为 D，ALR / ILR 为 D−1）。</summary>
    public required int Dimension { get; init; }
    /// <summary>坐标，行优先（n × Dimension）。</summary>
    public required double[] Y { get; init; }
    /// <summary>坐标表的列名。</summary>
    public required string[] CoordinateNames { get; init; }
    /// <summary>相关矩阵图上的短名。</summary>
    public required string[] ShortNames { get; init; }
    /// <summary>原始（闭合）数据的相关矩阵（D × D）。</summary>
    public required double[] RawCorrelation { get; init; }
    /// <summary>变换之后的相关矩阵（Dimension × Dimension）。</summary>
    public required double[] Correlation { get; init; }
    public required OffDiagonalStat RawStat { get; init; }
    public required OffDiagonalStat Stat { get; init; }

    public int Count => Prepared.Count;
    public int PartCount => Prepared.PartCount;
    public string[] PartNames => Prepared.Names;
}

public sealed class ClrResult : LogRatioResult
{
    /// <summary>每个样品 Σ clr 的最大绝对偏差（应接近 0）。</summary>
    public required double MaxSumDeviation { get; init; }
    public required PcaResult Pca { get; init; }
}

public sealed class AlrResult : LogRatioResult
{
    public required int Denominator { get; init; }
    /// <summary>总方差最小的成分（最稳定的分母）。</summary>
    public required int BestDenominator { get; init; }
    /// <summary>每个成分作分母时对数比的总方差。</summary>
    public required double[] DenominatorScores { get; init; }
    /// <summary>作为分子的成分序号（去掉分母）。</summary>
    public required int[] Numerators { get; init; }
}

public sealed class IlrResult : LogRatioResult
{
    /// <summary>序贯二分划分矩阵（K × D，取值 +1 / −1 / 0）。</summary>
    public required int[][] Sbp { get; init; }
    /// <summary>正交基 ψ（K × D）。</summary>
    public required double[][] Psi { get; init; }
    public required double OrthogonalityError { get; init; }
    public required BalanceNode Tree { get; init; }
}

/// <summary>SBP 校验结果。</summary>
public enum SbpProblemKind { WrongBalanceCount, NeedsBothGroups, NotAnExistingGroup, UnsplitGroups }

public sealed record SbpProblem(SbpProblemKind Kind, int Balance);

/// <summary>平衡树节点：叶子是一个成分，内部节点是一个平衡。</summary>
public sealed class BalanceNode
{
    public required int[] Parts { get; init; }
    public int Balance { get; init; } = -1;
    public BalanceNode? Plus { get; init; }
    public BalanceNode? Minus { get; init; }
    public bool IsLeaf => Plus == null;
    public int Part => Parts[0];
}

/// <summary>对数比变换所需的预计算量（对数比变异矩阵、原始相关矩阵），三个工具共用。</summary>
public sealed class LogRatioContext
{
    public LogRatioContext(PreparedData prepared)
    {
        Prepared = prepared;
        Variation = LogRatioTransforms.VariationMatrix(prepared);
        RawCorrelation = ClosureMath.Correlation(prepared.X, prepared.Count, prepared.PartCount);
    }

    public PreparedData Prepared { get; }
    /// <summary>对数比变异矩阵 τ[a,b] = var(ln(xₐ/x_b))。</summary>
    public double[,] Variation { get; }
    public double[] RawCorrelation { get; }
}

public static class LogRatioTransforms
{
    /// <summary>对数比变异矩阵：τ[a,b] = 样品方差 var(Lₐ − L_b)，已按所选对数底换算。</summary>
    public static double[,] VariationMatrix(PreparedData p)
    {
        int d = p.PartCount, n = p.Count;
        var tau = new double[d, d];
        for (int a = 0; a < d; a++)
        {
            for (int b = a + 1; b < d; b++)
            {
                double mean = 0;
                for (int i = 0; i < n; i++) mean += p.L[i * d + a] - p.L[i * d + b];
                mean /= n;
                double s = 0;
                for (int i = 0; i < n; i++)
                {
                    double diff = p.L[i * d + a] - p.L[i * d + b] - mean;
                    s += diff * diff;
                }
                tau[a, b] = tau[b, a] = s / (n - 1);
            }
        }
        return tau;
    }

    // ------------------------------------------------------------------ CLR

    public static ClrResult Clr(LogRatioContext ctx)
    {
        var p = ctx.Prepared;
        int n = p.Count, d = p.PartCount;
        var y = new double[n * d];
        double deviation = 0;
        for (int i = 0; i < n; i++)
        {
            double mean = 0;
            for (int j = 0; j < d; j++) mean += p.L[i * d + j];
            mean /= d;
            double sum = 0;
            for (int j = 0; j < d; j++)
            {
                y[i * d + j] = p.L[i * d + j] - mean;
                sum += y[i * d + j];
            }
            deviation = Math.Max(deviation, Math.Abs(sum));
        }

        var corr = ClosureMath.Correlation(y, n, d);
        return new ClrResult
        {
            Prepared = p,
            Dimension = d,
            Y = y,
            CoordinateNames = p.Names.Select(s => $"clr({s})").ToArray(),
            ShortNames = p.Names,
            RawCorrelation = ctx.RawCorrelation,
            Correlation = corr,
            RawStat = ClosureMath.OffDiagonal(ctx.RawCorrelation, d),
            Stat = ClosureMath.OffDiagonal(corr, d),
            MaxSumDeviation = deviation,
            Pca = ClosureMath.Pca(y, n, d),
        };
    }

    // ------------------------------------------------------------------ ALR

    /// <summary>每个成分作分母时，全部对数比的总方差；返回得分与最小者。</summary>
    public static (double[] Scores, int Best) EvaluateDenominators(LogRatioContext ctx)
    {
        int d = ctx.Prepared.PartCount;
        var scores = new double[d];
        for (int k = 0; k < d; k++)
        {
            double s = 0;
            for (int j = 0; j < d; j++)
                if (j != k) s += ctx.Variation[j, k];
            scores[k] = s;
        }
        int best = 0;
        for (int k = 1; k < d; k++)
            if (scores[k] < scores[best]) best = k;
        return (scores, best);
    }

    /// <param name="denominator">分母成分序号；null 表示自动选择总方差最小者。</param>
    public static AlrResult Alr(LogRatioContext ctx, int? denominator, string logName)
    {
        var p = ctx.Prepared;
        int n = p.Count, d = p.PartCount, k = d - 1;
        var (scores, best) = EvaluateDenominators(ctx);
        int den = denominator.HasValue ? Math.Clamp(denominator.Value, 0, d - 1) : best;
        int[] numerators = Enumerable.Range(0, d).Where(j => j != den).ToArray();

        var y = new double[n * k];
        for (int i = 0; i < n; i++)
            for (int c = 0; c < k; c++) y[i * k + c] = p.L[i * d + numerators[c]] - p.L[i * d + den];

        var corr = ClosureMath.Correlation(y, n, k);
        return new AlrResult
        {
            Prepared = p,
            Dimension = k,
            Y = y,
            CoordinateNames = numerators.Select(j => $"{logName}({p.Names[j]}/{p.Names[den]})").ToArray(),
            ShortNames = numerators.Select(j => p.Names[j]).ToArray(),
            RawCorrelation = ctx.RawCorrelation,
            Correlation = corr,
            RawStat = ClosureMath.OffDiagonal(ctx.RawCorrelation, d),
            Stat = ClosureMath.OffDiagonal(corr, k),
            Denominator = den,
            BestDenominator = best,
            DenominatorScores = scores,
            Numerators = numerators,
        };
    }

    // ------------------------------------------------------------------ ILR

    private sealed class Cluster
    {
        public required List<int> Indices { get; init; }
        public Cluster? Left { get; init; }
        public Cluster? Right { get; init; }
    }

    /// <summary>按对数比变异度做平均连接层次聚类，再展开为 SBP（广度优先，根节点为 B1）。</summary>
    public static int[][] TreeSbp(double[,] variation, int d)
    {
        var clusters = Enumerable.Range(0, d).Select(i => new Cluster { Indices = [i] }).ToList();
        while (clusters.Count > 1)
        {
            int bi = 0, bj = 1;
            double bestDistance = double.MaxValue;
            for (int i = 0; i < clusters.Count; i++)
            {
                for (int j = i + 1; j < clusters.Count; j++)
                {
                    double s = 0;
                    foreach (int a in clusters[i].Indices)
                        foreach (int b in clusters[j].Indices) s += variation[a, b];
                    s /= clusters[i].Indices.Count * clusters[j].Indices.Count;
                    if (s < bestDistance)
                    {
                        bestDistance = s;
                        bi = i;
                        bj = j;
                    }
                }
            }

            var merged = new Cluster
            {
                Indices = clusters[bi].Indices.Concat(clusters[bj].Indices).ToList(),
                Left = clusters[bi],
                Right = clusters[bj],
            };
            var left = clusters[bi];
            var right = clusters[bj];
            clusters.Remove(left);
            clusters.Remove(right);
            clusters.Add(merged);
        }

        var rows = new List<int[]>();
        var queue = new Queue<Cluster>();
        queue.Enqueue(clusters[0]);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node.Left == null || node.Right == null) continue;
            var row = new int[d];
            foreach (int j in node.Left.Indices) row[j] = 1;
            foreach (int j in node.Right.Indices) row[j] = -1;
            rows.Add(row);
            queue.Enqueue(node.Left);
            queue.Enqueue(node.Right);
        }
        return rows.ToArray();
    }

    /// <summary>Pivot 坐标：第 k 个平衡把成分 k 与其后全部成分分开。</summary>
    public static int[][] PivotSbp(int d) =>
        Enumerable.Range(0, d - 1).Select(k => Enumerable.Range(0, d).Select(j => j == k ? 1 : j > k ? -1 : 0).ToArray()).ToArray();

    /// <summary>校验 SBP 是否为合法的序贯二分；合法返回 null。</summary>
    public static SbpProblem? ValidateSbp(IReadOnlyList<int[]> sbp, int d)
    {
        if (sbp.Count != d - 1) return new SbpProblem(SbpProblemKind.WrongBalanceCount, 0);

        var pool = new List<string> { string.Join(',', Enumerable.Range(0, d)) };
        for (int k = 0; k < sbp.Count; k++)
        {
            var nonZero = new List<int>();
            var plus = new List<int>();
            var minus = new List<int>();
            for (int j = 0; j < d; j++)
            {
                int v = sbp[k][j];
                if (v == 0) continue;
                nonZero.Add(j);
                (v > 0 ? plus : minus).Add(j);
            }

            if (plus.Count == 0 || minus.Count == 0) return new SbpProblem(SbpProblemKind.NeedsBothGroups, k);
            int at = pool.IndexOf(string.Join(',', nonZero));
            if (at < 0) return new SbpProblem(SbpProblemKind.NotAnExistingGroup, k);
            pool.RemoveAt(at);
            if (plus.Count > 1) pool.Add(string.Join(',', plus));
            if (minus.Count > 1) pool.Add(string.Join(',', minus));
        }
        return pool.Count > 0 ? new SbpProblem(SbpProblemKind.UnsplitGroups, 0) : null;
    }

    /// <summary>由合法的 SBP 构造平衡树。</summary>
    public static BalanceNode BuildTree(IReadOnlyList<int[]> sbp, int d)
    {
        var byGroup = new Dictionary<string, int>();
        for (int k = 0; k < sbp.Count; k++)
            byGroup[string.Join(',', Enumerable.Range(0, d).Where(j => sbp[k][j] != 0))] = k;

        BalanceNode Build(int[] parts)
        {
            if (parts.Length == 1 || !byGroup.TryGetValue(string.Join(',', parts), out int k))
                return new BalanceNode { Parts = parts.Length == 0 ? [0] : [parts[0]] };
            var row = sbp[k];
            return new BalanceNode
            {
                Parts = parts,
                Balance = k,
                Plus = Build(parts.Where(j => row[j] > 0).ToArray()),
                Minus = Build(parts.Where(j => row[j] < 0).ToArray()),
            };
        }

        return Build(Enumerable.Range(0, d).ToArray());
    }

    /// <summary>计算 ILR。<paramref name="sbp"/> 必须已通过 <see cref="ValidateSbp"/>。</summary>
    public static IlrResult Ilr(LogRatioContext ctx, int[][] sbp)
    {
        var p = ctx.Prepared;
        int n = p.Count, d = p.PartCount, k = d - 1;
        var y = new double[n * k];
        var psi = new double[k][];

        for (int b = 0; b < k; b++)
        {
            int r = sbp[b].Count(v => v > 0), s = sbp[b].Count(v => v < 0);
            double plus = Math.Sqrt(s / (double)(r * (r + s)));
            double minus = -Math.Sqrt(r / (double)(s * (r + s)));
            psi[b] = sbp[b].Select(v => v > 0 ? plus : v < 0 ? minus : 0).ToArray();
            for (int i = 0; i < n; i++)
            {
                double t = 0;
                for (int j = 0; j < d; j++)
                    if (psi[b][j] != 0) t += psi[b][j] * p.L[i * d + j];
                y[i * k + b] = t;
            }
        }

        double orthogonality = 0;
        for (int a = 0; a < k; a++)
        {
            for (int b = 0; b < k; b++)
            {
                double dot = 0;
                for (int j = 0; j < d; j++) dot += psi[a][j] * psi[b][j];
                orthogonality = Math.Max(orthogonality, Math.Abs(dot - (a == b ? 1 : 0)));
            }
        }

        var corr = ClosureMath.Correlation(y, n, k);
        var names = Enumerable.Range(1, k).Select(i => $"B{i}").ToArray();
        return new IlrResult
        {
            Prepared = p,
            Dimension = k,
            Y = y,
            CoordinateNames = names,
            ShortNames = names,
            RawCorrelation = ctx.RawCorrelation,
            Correlation = corr,
            RawStat = ClosureMath.OffDiagonal(ctx.RawCorrelation, d),
            Stat = ClosureMath.OffDiagonal(corr, k),
            Sbp = sbp,
            Psi = psi,
            OrthogonalityError = orthogonality,
            Tree = BuildTree(sbp, d),
        };
    }
}
