using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace GeoChemistryNexus.Services.Geochemistry.Closure;

public enum ClosureInputErrorKind { TooFewSamples, NotANumber, NegativeValue, TooManyGroups }

/// <summary>输入表的第一个问题；行列号均从 1 开始。</summary>
public sealed record ClosureInputError(ClosureInputErrorKind Kind, int Row, string Part, string Text, int Count);

public sealed record ClosureReadResult(CompositionTable? Table, ClosureInputError? Error, int FilledRows)
{
    public bool IsEmpty => Table == null && Error == null;
}

/// <summary>把输入表的文本单元格转成成分表。分类列、样品列在前，其余列与 <see cref="CompositionSchema"/> 一一对应。</summary>
public static class ClosureTableReader
{
    private static readonly Regex BelowDetection = new(@"^\s*(<|nd\b|n\.d\.|bdl\b|b\.d\.l)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <param name="rows">每个元素是一行（可短于列数，缺失当作空白）；<paramref name="firstRowNumber"/> 是第一行在表中的行号（1 起）。</param>
    public static ClosureReadResult Read(IReadOnlyList<string[]> rows, int firstRowNumber, CompositionSchema schema, string ungroupedName, long version)
    {
        int d = schema.PartCount;
        var filled = new List<(int Row, string[] Cells)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var cells = rows[i];
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            filled.Add((firstRowNumber + i, cells));
        }
        if (filled.Count == 0) return new ClosureReadResult(null, null, 0);

        string Cell(string[] cells, int index) => index < cells.Length ? (cells[index] ?? "").Trim() : "";

        // 第一行若在成分列里出现既不是数字、也不是“低于检出限”标记的文字，就当作表头。
        var first = filled[0].Cells;
        bool hasHeader = Enumerable.Range(0, d).Any(j =>
        {
            string s = Cell(first, j + 2);
            return s.Length > 0 && !BelowDetection.IsMatch(s) && !TryNumber(s, out _);
        });
        if (hasHeader) filled.RemoveAt(0);

        if (filled.Count < ClosureLimits.MinSamples)
            return new ClosureReadResult(null, new ClosureInputError(ClosureInputErrorKind.TooFewSamples, 0, "", "", filled.Count), filled.Count);

        int n = filled.Count;
        var values = new double[n * d];
        var names = new string[n];
        var groupIndex = new int[n];
        var groupNames = new List<string>();

        for (int i = 0; i < n; i++)
        {
            var (rowNumber, cells) = filled[i];
            string name = Cell(cells, 1);
            names[i] = name.Length > 0 ? name : "S-" + (i + 1);

            for (int j = 0; j < d; j++)
            {
                string s = Cell(cells, j + 2);
                double v;
                if (s.Length == 0 || BelowDetection.IsMatch(s)) v = 0;
                else if (TryNumber(s, out double parsed)) v = parsed;
                else return new ClosureReadResult(null, new ClosureInputError(ClosureInputErrorKind.NotANumber, rowNumber, schema.Parts[j].Symbol, s, 0), n);

                if (v < 0)
                    return new ClosureReadResult(null, new ClosureInputError(ClosureInputErrorKind.NegativeValue, rowNumber, schema.Parts[j].Symbol, s, 0), n);
                values[i * d + j] = v;
            }

            string group = Cell(cells, 0);
            if (group.Length == 0) group = ungroupedName;
            int g = groupNames.IndexOf(group);
            if (g < 0)
            {
                groupNames.Add(group);
                g = groupNames.Count - 1;
            }
            groupIndex[i] = g;
        }

        if (groupNames.Count > ClosurePalette.MaxGroups)
            return new ClosureReadResult(null, new ClosureInputError(ClosureInputErrorKind.TooManyGroups, 0, "", "", groupNames.Count), n);

        var groups = groupNames.Select((g, k) => new CompositionGroup(g, ClosurePalette.Group[k])).ToList();
        return new ClosureReadResult(new CompositionTable(d, values, names, groupIndex, groups, version), null, n);
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
