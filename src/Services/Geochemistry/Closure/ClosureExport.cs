using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

/// <summary>结果文件的内容：CSV 文本与参数记录。纯文本生成，不涉及界面。</summary>
public static class ClosureExport
{
    private static string Num(double v, string format = "R") => v.ToString(format, CultureInfo.InvariantCulture);

    private static string Esc(string? s)
    {
        s ??= "";
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    private static string Line(IEnumerable<string> cells) => string.Join(",", cells.Select(Esc));

    /// <summary>坐标表：分类、样品、各坐标；CLR 附 Σ 检查列。</summary>
    public static string CoordinatesCsv(LogRatioResult r, CompositionTable table, string categoryHeader, string sampleHeader)
    {
        bool clr = r is ClrResult;
        var sb = new StringBuilder();
        var head = new List<string> { categoryHeader, sampleHeader };
        head.AddRange(r.CoordinateNames);
        if (clr) head.Add("Σ");
        sb.AppendLine(Line(head));

        int k = r.Dimension;
        for (int i = 0; i < r.Count; i++)
        {
            int row = r.Prepared.Rows[i];
            var cells = new List<string> { table.Groups[table.GroupIndex[row]].Name, table.SampleNames[row] };
            double sum = 0;
            for (int c = 0; c < k; c++)
            {
                double v = r.Y[i * k + c];
                sum += v;
                cells.Add(Num(v, "F6"));
            }
            if (clr) cells.Add(Num(sum, "E3"));
            sb.AppendLine(Line(cells));
        }
        return sb.ToString();
    }

    /// <summary>相关矩阵：原始（闭合）数据与变换之后各一块。</summary>
    public static string CorrelationCsv(LogRatioResult r, string rawTitle, string afterTitle)
    {
        var sb = new StringBuilder();
        void Block(string title, string[] names, double[] m, int d)
        {
            sb.AppendLine(Line([title]));
            sb.AppendLine(Line(new[] { "" }.Concat(names)));
            for (int a = 0; a < d; a++)
                sb.AppendLine(Line(new[] { names[a] }.Concat(Enumerable.Range(0, d).Select(b => Num(m[a * d + b], "F4")))));
        }

        Block(rawTitle, r.PartNames, r.RawCorrelation, r.PartCount);
        sb.AppendLine();
        Block(afterTitle, r.ShortNames, r.Correlation, r.Dimension);
        return sb.ToString();
    }

    /// <summary>ALR 分母评估：每个成分作分母时的对数比总方差。</summary>
    public static string DenominatorCsv(AlrResult r, string partHeader, string varianceHeader, string bestHeader, string selectedHeader)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Line([partHeader, varianceHeader, bestHeader, selectedHeader]));
        for (int j = 0; j < r.PartCount; j++)
            sb.AppendLine(Line([r.PartNames[j], Num(r.DenominatorScores[j], "F6"), j == r.BestDenominator ? "1" : "0", j == r.Denominator ? "1" : "0"]));
        return sb.ToString();
    }

    /// <summary>SBP 矩阵（+1 / −1 / 0）与正交基 ψ。</summary>
    public static string SbpCsv(IlrResult r, string sbpTitle, string psiTitle)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Line([sbpTitle]));
        sb.AppendLine(Line(new[] { "" }.Concat(r.PartNames)));
        for (int b = 0; b < r.Dimension; b++)
            sb.AppendLine(Line(new[] { $"B{b + 1}" }.Concat(r.Sbp[b].Select(v => v.ToString(CultureInfo.InvariantCulture)))));
        sb.AppendLine();
        sb.AppendLine(Line([psiTitle]));
        sb.AppendLine(Line(new[] { "" }.Concat(r.PartNames)));
        for (int b = 0; b < r.Dimension; b++)
            sb.AppendLine(Line(new[] { $"B{b + 1}" }.Concat(r.Psi[b].Select(v => Num(v, "F8")))));
        return sb.ToString();
    }

    /// <summary>参数记录（JSON），便于复现。</summary>
    public static string ParametersJson(ClosureTool tool, CompositionKind kind, CompositionSchema schema, ClosureSettings s, LogRatioResult r, string? basisName)
    {
        var data = new Dictionary<string, object?>
        {
            ["tool"] = tool.ToString().ToUpperInvariant(),
            ["kind"] = kind.ToString().ToLowerInvariant(),
            ["unit"] = schema.Unit,
            ["parts"] = r.PartNames,
            ["samplesInput"] = r.Count + r.Prepared.Dropped,
            ["samplesUsed"] = r.Count,
            ["samplesDropped"] = r.Prepared.Dropped,
            ["zerosReplaced"] = r.Prepared.Replaced,
            ["zeroHandling"] = s.Zero.ToString(),
            ["detectionLimit"] = s.DetectionLimit,
            ["replacementFractionPercent"] = s.ReplaceFraction,
            ["delta"] = s.Delta,
            ["reclose"] = s.Reclose,
            ["kappa"] = s.Kappa,
            ["logBase"] = s.Base switch { LogBase.E => "e", LogBase.Two => "2", _ => "10" },
            ["meanCorrelationRaw"] = r.RawStat.Mean,
            ["meanCorrelationAfter"] = r.Stat.Mean,
            ["exportedAt"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        };

        switch (r)
        {
            case AlrResult a:
                data["denominator"] = a.PartNames[a.Denominator];
                data["bestDenominator"] = a.PartNames[a.BestDenominator];
                break;
            case IlrResult:
                data["basis"] = basisName;
                break;
            case ClrResult c:
                data["maxSumDeviation"] = c.MaxSumDeviation;
                break;
        }

        return JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
