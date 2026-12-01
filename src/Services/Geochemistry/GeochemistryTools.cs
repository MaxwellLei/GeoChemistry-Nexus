using System.Collections.Generic;
using System.Linq;
using GeoChemistryNexus.Services.Geochemistry.Closure;

namespace GeoChemistryNexus.Services.Geochemistry;

/// <summary>“地球化学”模块里的全部工具。分形组尚未实现，只在列表里占位。</summary>
public enum GeochemistryTool { CaFractal, SaFractal, Lsa, Mfs, Clr, Alr, Ilr }

public enum GeochemistryToolGroup { Fractal, Closure }

/// <summary>工具目录里的一项。名称与说明走语言资源，缩写与文献是固定文字。</summary>
public sealed record GeochemistryToolInfo(
    GeochemistryTool Tool,
    GeochemistryToolGroup Group,
    string Short,
    string NameKey,
    string NameFallback,
    string Subtitle,
    bool IsAvailable)
{
    public string Name => GeoText.T(NameKey, NameFallback);

    public ClosureTool? ClosureTool => Tool switch
    {
        GeochemistryTool.Clr => Closure.ClosureTool.Clr,
        GeochemistryTool.Alr => Closure.ClosureTool.Alr,
        GeochemistryTool.Ilr => Closure.ClosureTool.Ilr,
        _ => null,
    };
}

public static class GeochemistryCatalog
{
    public static IReadOnlyList<GeochemistryToolInfo> All { get; } =
    [
        new(GeochemistryTool.Clr, GeochemistryToolGroup.Closure, "CLR", "gchem_tool_clr", "Centered log-ratio", "Aitchison · 1982", true),
        new(GeochemistryTool.Alr, GeochemistryToolGroup.Closure, "ALR", "gchem_tool_alr", "Additive log-ratio", "Aitchison · 1982", true),
        new(GeochemistryTool.Ilr, GeochemistryToolGroup.Closure, "ILR", "gchem_tool_ilr", "Isometric log-ratio", "Egozcue et al. · 2003", true),
        new(GeochemistryTool.CaFractal, GeochemistryToolGroup.Fractal, "C–A", "gchem_tool_ca", "Concentration–Area", "Cheng et al. · 1994", false),
        new(GeochemistryTool.SaFractal, GeochemistryToolGroup.Fractal, "S–A", "gchem_tool_sa", "Power Spectrum–Area", "Cheng et al. · 2000", false),
        new(GeochemistryTool.Lsa, GeochemistryToolGroup.Fractal, "LSA", "gchem_tool_lsa", "Local Singularity", "Cheng · 2007", false),
        new(GeochemistryTool.Mfs, GeochemistryToolGroup.Fractal, "MFS", "gchem_tool_mfs", "Multifractal Spectrum", "Box counting · Legendre", false),
    ];

    public static GeochemistryToolInfo Get(GeochemistryTool tool) => All.First(t => t.Tool == tool);

    public static string GroupTitle(GeochemistryToolGroup group) => group == GeochemistryToolGroup.Fractal
        ? GeoText.T("gchem_group_fractal", "Fractal")
        : GeoText.T("gchem_group_closure", "Closure correction");
}

/// <summary>模块内的本地化取词：键写在语言资源里，缺失时用英文兜底。</summary>
public static class GeoText
{
    public static string T(string key, string fallback) => LanguageService.GetString(key, fallback);

    public static string F(string key, string fallback, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, T(key, fallback), args);

    /// <summary>当前界面是否为中文（简体 / 繁体）。</summary>
    public static bool IsChinese => LanguageService.CurrentLanguage.StartsWith("zh", System.StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 说明文档以简体中文为准。简体界面用 zh；英文界面用 en；
    /// 其余界面语言用 <see cref="GeoDocI18n"/> 中以英文原文为键的整篇译文。缺译文时，中文界面回退简体，其他界面回退英文。
    /// </summary>
    public static string Pick(string zh, string en)
    {
        string language = LanguageService.CurrentLanguage;
        if (language.StartsWith("zh-CN", System.StringComparison.OrdinalIgnoreCase)) return zh;
        if (language.StartsWith("en", System.StringComparison.OrdinalIgnoreCase)) return en;
        if (GeoDocI18n.TryGet(language, en, out string translated)) return translated;
        return IsChinese ? zh : en;
    }
}
