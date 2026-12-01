using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>示例数据：模拟由辉长岩过渡到花岗岩的 150 个样品（主量按 wt%、微量按 ppm）。</summary>
public static class ClosureSampleData
{
    public const int SampleCount = 150;

    public static CompositionTable Generate(CompositionSchema schema, IReadOnlyList<string> groupNames, long version)
    {
        var parts = schema.Parts;
        int d = parts.Count;
        var rng = new Random(schema.Kind == CompositionKind.Major ? 11 : 23);
        var values = new double[SampleCount * d];
        var names = new string[SampleCount];
        var group = new int[SampleCount];

        double Gauss()
        {
            double u = 0;
            while (u == 0) u = rng.NextDouble();
            return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * rng.NextDouble());
        }

        for (int i = 0; i < SampleCount; i++)
        {
            double t = rng.NextDouble();
            double dilution = schema.Kind == CompositionKind.Trace ? Math.Exp(Gauss() * .18) : 1;
            var raw = new double[d];
            for (int j = 0; j < d; j++)
            {
                var p = parts[j];
                raw[j] = Math.Exp(Math.Log(p.Low) + (Math.Log(p.High) - Math.Log(p.Low)) * t + Gauss() * p.LogSd);
            }

            double sum = raw.Sum();
            double total = schema.Kind == CompositionKind.Major ? 99.2 + Gauss() * .6 : 0;
            for (int j = 0; j < d; j++)
            {
                double v = schema.Kind == CompositionKind.Major ? raw[j] / sum * total : raw[j] * dilution;
                v = Math.Round(v, 2);
                if (v < schema.ZeroBelow) v = 0;
                values[i * d + j] = v;
            }

            group[i] = t < .33 ? 0 : t < .66 ? 1 : 2;
            names[i] = "GR-" + (i + 1).ToString("D3");
        }

        var groups = groupNames.Take(3).Select((n, i) => new CompositionGroup(n, ClosurePalette.Group[i])).ToList();
        return new CompositionTable(d, values, names, group, groups, version);
    }
}
