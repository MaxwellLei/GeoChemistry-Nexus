using System;
using System.Collections.Generic;
using System.Linq;

namespace GeoChemistryNexus.Helpers;

internal sealed class TemplateLanguageCoverage
{
    private readonly HashSet<string> _complete = new(AppCultureRegistry.SupportedCodes, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> MissingLanguages =>
        AppCultureRegistry.SupportedCodes.Where(code => !_complete.Contains(code)).ToArray();

    public void Check(IEnumerable<KeyValuePair<string, string>>? translations, bool required = false, bool allowNeutralCode = false)
    {
        var translated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, value) in translations ?? [])
        {
            if (!string.IsNullOrWhiteSpace(value) && AppCultureRegistry.TryNormalize(code, out string normalized))
                translated.Add(normalized);
        }

        // Optional fields that are blank in every language do not need translations.
        if (!required && translated.Count == 0)
            return;

        _complete.RemoveWhere(code => !translated.Contains(code) &&
            !(allowNeutralCode && HasUnambiguousNeutralTranslation(code, translated)));
    }

    private static bool HasUnambiguousNeutralTranslation(string code, HashSet<string> translations)
    {
        string language = code.Split('-')[0];
        // EPMA accepts neutral codes such as "en". Require a specific code when multiple variants are supported.
        return translations.Contains(language) && AppCultureRegistry.SupportedCodes.Count(supported =>
            supported.Split('-')[0].Equals(language, StringComparison.OrdinalIgnoreCase)) == 1;
    }
}
