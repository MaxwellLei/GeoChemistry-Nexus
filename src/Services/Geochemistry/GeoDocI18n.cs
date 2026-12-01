using System;
using System.Collections.Generic;

namespace GeoChemistryNexus.Services.Geochemistry;

/// <summary>
/// 地球化学与标准矿物说明文档的多语言译文。键为英文原文（与 L(zh, en) 中的 en 完全一致）。
/// 简体中文和英文不经过这里；其余界面语言必须整篇覆盖，避免同一篇说明混用两种语言。
/// </summary>
public static partial class GeoDocI18n
{
    private static readonly Dictionary<string, Dictionary<string, string>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    public static bool TryGet(string languageCode, string english, out string translated)
    {
        translated = english;
        if (string.IsNullOrEmpty(languageCode) || string.IsNullOrEmpty(english)) return false;
        var table = GetTable(languageCode);
        return table != null && table.TryGetValue(english, out translated!);
    }

    private static Dictionary<string, string>? GetTable(string code)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(code, out var cached)) return cached;
            var table = Build(code);
            if (table != null) Cache[code] = table;
            return table;
        }
    }

    private static Dictionary<string, string>? Build(string code)
    {
        if (code.Equals("zh-TW", StringComparison.OrdinalIgnoreCase)) return ZhTw();
        if (code.Equals("ja-JP", StringComparison.OrdinalIgnoreCase)) return JaJp();
        if (code.Equals("ko-KR", StringComparison.OrdinalIgnoreCase)) return KoKr();
        if (code.Equals("de-DE", StringComparison.OrdinalIgnoreCase)) return DeDe();
        if (code.Equals("es-ES", StringComparison.OrdinalIgnoreCase)) return EsEs();
        if (code.Equals("fr-FR", StringComparison.OrdinalIgnoreCase)) return FrFr();
        if (code.Equals("pt-BR", StringComparison.OrdinalIgnoreCase)) return PtBr();
        if (code.Equals("ru-RU", StringComparison.OrdinalIgnoreCase)) return RuRu();
        return null;
    }
}
