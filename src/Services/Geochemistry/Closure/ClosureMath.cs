using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>相关矩阵非对角元素的统计：平均 r 与负相关占比。</summary>
public readonly record struct OffDiagonalStat(double Mean, double NegativeFraction);

/// <summary>主成分分析结果。</summary>
public sealed class PcaResult
{
    /// <summary>特征值（降序）。</summary>
    public required double[] Eigenvalues { get; init; }
    /// <summary>载荷：<c>Loadings[变量, 主成分]</c>，单位特征向量。</summary>
    public required double[,] Loadings { get; init; }
    /// <summary>前三个主成分得分，行优先（n × 3；不足三个时多余列为 0）。</summary>
    public required double[] Scores { get; init; }
    public required double Total { get; init; }
    public double VarianceShare(int component) => Total > 0 && component < Eigenvalues.Length ? Eigenvalues[component] / Total : 0;
}

/// <summary>闭合效应校正使用的纯数值例程，输入输出均为行优先的一维数组。</summary>
public static class ClosureMath
{
    /// <summary>皮尔逊相关矩阵（d × d，行优先）；常量列的相关系数记为 0（对角线为 1）。</summary>
    public static double[] Correlation(double[] data, int n, int d)
    {
        var mean = new double[d];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < d; j++) mean[j] += data[i * d + j];
        for (int j = 0; j < d; j++) mean[j] /= n;

        var cov = new double[d * d];
        var sd = new double[d];
        for (int a = 0; a < d; a++)
        {
            for (int b = a; b < d; b++)
            {
                double s = 0;
                for (int i = 0; i < n; i++) s += (data[i * d + a] - mean[a]) * (data[i * d + b] - mean[b]);
                cov[a * d + b] = cov[b * d + a] = s / (n - 1);
                if (a == b) sd[a] = Math.Sqrt(s / (n - 1));
            }
        }

        var corr = new double[d * d];
        for (int a = 0; a < d; a++)
            for (int b = 0; b < d; b++)
                corr[a * d + b] = sd[a] > 0 && sd[b] > 0 ? cov[a * d + b] / (sd[a] * sd[b]) : (a == b ? 1 : 0);
        return corr;
    }

    public static OffDiagonalStat OffDiagonal(double[] corr, int d)
    {
        double sum = 0;
        int count = 0, negative = 0;
        for (int a = 0; a < d; a++)
        {
            for (int b = a + 1; b < d; b++)
            {
                double v = corr[a * d + b];
                sum += v;
                count++;
                if (v < 0) negative++;
            }
        }
        return count == 0 ? new OffDiagonalStat(0, 0) : new OffDiagonalStat(sum / count, (double)negative / count);
    }

    /// <summary>对称矩阵的雅可比特征分解。返回特征值与以列存放的特征向量。</summary>
    public static (double[] Values, double[,] Vectors) JacobiEigen(double[,] symmetric)
    {
        int n = symmetric.GetLength(0);
        var a = (double[,])symmetric.Clone();
        var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;

        for (int sweep = 0; sweep < 60; sweep++)
        {
            double off = 0;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++) off += a[p, q] * a[p, q];
            if (off < 1e-22) break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-15) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double t = (theta < 0 ? -1 : 1) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                    for (int k = 0; k < n; k++)
                    {
                        double x = a[k, p], y = a[k, q];
                        a[k, p] = c * x - s * y;
                        a[k, q] = s * x + c * y;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double x = a[p, k], y = a[q, k];
                        a[p, k] = c * x - s * y;
                        a[q, k] = s * x + c * y;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double x = v[k, p], y = v[k, q];
                        v[k, p] = c * x - s * y;
                        v[k, q] = s * x + c * y;
                    }
                }
            }
        }

        var values = new double[n];
        for (int i = 0; i < n; i++) values[i] = a[i, i];
        return (values, v);
    }

    /// <summary>对（已中心化或未中心化的）数据做协方差矩阵 PCA。</summary>
    public static PcaResult Pca(double[] data, int n, int d)
    {
        var mean = new double[d];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < d; j++) mean[j] += data[i * d + j];
        for (int j = 0; j < d; j++) mean[j] /= n;

        var cov = new double[d, d];
        for (int a = 0; a < d; a++)
        {
            for (int b = a; b < d; b++)
            {
                double s = 0;
                for (int i = 0; i < n; i++) s += (data[i * d + a] - mean[a]) * (data[i * d + b] - mean[b]);
                cov[a, b] = cov[b, a] = s / (n - 1);
            }
        }

        var (values, vectors) = JacobiEigen(cov);
        int[] order = Enumerable.Range(0, d).OrderByDescending(i => values[i]).ToArray();
        var eigenvalues = order.Select(i => values[i]).ToArray();
        var loadings = new double[d, d];
        for (int j = 0; j < d; j++)
            for (int k = 0; k < d; k++) loadings[j, k] = vectors[j, order[k]];

        var scores = new double[n * 3];
        for (int i = 0; i < n; i++)
        {
            for (int k = 0; k < Math.Min(3, d); k++)
            {
                double s = 0;
                for (int j = 0; j < d; j++) s += (data[i * d + j] - mean[j]) * loadings[j, k];
                scores[i * 3 + k] = s;
            }
        }

        return new PcaResult
        {
            Eigenvalues = eigenvalues,
            Loadings = loadings,
            Scores = scores,
            Total = eigenvalues.Sum(x => Math.Max(x, 0)),
        };
    }

    /// <summary>分位数（最近邻），<paramref name="sorted"/> 需已升序。</summary>
    public static double Quantile(IReadOnlyList<double> sorted, double q)
    {
        if (sorted.Count == 0) return double.NaN;
        int index = (int)Math.Round(q * (sorted.Count - 1));
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }
}
