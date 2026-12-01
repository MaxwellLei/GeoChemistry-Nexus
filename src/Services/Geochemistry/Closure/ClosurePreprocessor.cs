using System;
using System.Collections.Generic;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>预处理：零值处理 → 重新闭合 → 对数。</summary>
public static class ClosurePreprocessor
{
    public static PreparedData Prepare(CompositionTable table, CompositionSchema schema, ClosureSettings settings)
    {
        int d = table.PartCount;
        var rows = new List<int>();
        var closed = new List<double>(table.Count * d);
        int replaced = 0, dropped = 0;
        double delta = settings.Delta;
        var row = new double[d];

        for (int i = 0; i < table.Count; i++)
        {
            int zeros = 0;
            double positiveSum = 0;
            for (int j = 0; j < d; j++)
            {
                row[j] = table[i, j];
                if (row[j] <= 0) zeros++;
                else positiveSum += row[j];
            }

            if (zeros > 0)
            {
                if (settings.Zero == ZeroHandling.DropSamples)
                {
                    dropped++;
                    continue;
                }

                if (settings.Zero == ZeroHandling.MultiplicativeReplacement)
                {
                    // 乘法替换：零值取 δ，其余按比例缩小，使非零成分之间的比值保持不变。
                    double scale = positiveSum > 0 ? 1 - zeros * delta / positiveSum : 0;
                    if (!(scale > 0))
                    {
                        dropped++;   // 全为零，或 δ 之和不小于样品总量，无法替换
                        continue;
                    }

                    for (int j = 0; j < d; j++) row[j] = row[j] <= 0 ? delta : row[j] * scale;
                    replaced += zeros;
                }
            }

            if (settings.Reclose)
            {
                double sum = 0;
                for (int j = 0; j < d; j++) sum += row[j];
                if (!(sum > 0))
                {
                    dropped++;
                    continue;
                }
                for (int j = 0; j < d; j++) row[j] = row[j] * settings.Kappa / sum;
            }

            rows.Add(i);
            closed.AddRange(row);
        }

        var x = closed.ToArray();
        var l = new double[x.Length];
        double factor = settings.LogFactor;
        for (int k = 0; k < x.Length; k++) l[k] = Math.Log(x[k]) * factor;

        var names = new string[d];
        for (int j = 0; j < d; j++) names[j] = schema.Parts[j].Symbol;

        return new PreparedData
        {
            PartCount = d,
            Count = rows.Count,
            Rows = rows.ToArray(),
            X = x,
            L = l,
            Replaced = replaced,
            Dropped = dropped,
            Names = names,
        };
    }
}
