using System;
using System.Globalization;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.SmartFormat;
using UnityEngine.Localization.SmartFormat.Core.Extensions;
using UnityEngine.Localization.SmartFormat.Extensions;
using UnityEngine.Localization.SmartFormat.Utilities;

/// <summary>
/// Preserves Portuguese regions instead of the package's two-letter culture lookup.
/// Cardinal contract: one|other, or one|many|other (ordinary numbers, no compact exponent).
/// Pass decimal when visible fractional zeros matter: 1m and 1.0m are different in pt-PT.
/// All other languages and explicit custom plural providers retain the package behaviour.
/// </summary>
[Serializable]
public sealed class ProjectSRegionalPluralFormatter : PluralLocalizationFormatter
{
    protected override PluralRules.PluralRuleDelegate GetPluralRule(IFormattingInfo info)
    {
        string code = info.FormatterOptions;
        if (string.IsNullOrEmpty(code))
        {
            var provider = info.FormatDetails.Provider;
            if (provider?.GetFormat(typeof(CustomPluralRuleProvider)) is CustomPluralRuleProvider custom)
                return custom.GetPluralRule();
            code = provider is Locale locale ? locale.Identifier.Code : (provider as CultureInfo)?.Name;
            if (string.IsNullOrEmpty(code))
            {
                var selected = LocalizationSettings.SelectedLocaleAsync;
                if (selected.IsValid() && selected.IsDone) code = selected.Result?.Identifier.Code;
            }
        }
        if (string.Equals(code, "pt-PT", StringComparison.OrdinalIgnoreCase)) return Portugal;
        if (string.Equals(code, "pt-BR", StringComparison.OrdinalIgnoreCase)
            || string.Equals(code, "pt", StringComparison.OrdinalIgnoreCase)) return Brazil;
        return base.GetPluralRule(info);
    }

    static int Portugal(decimal value, int count) => Select(value, count, true);
    static int Brazil(decimal value, int count) => Select(value, count, false);

    static int Select(decimal value, int count, bool portugal)
    {
        if (count != 2 && count != 3)
            throw new FormatException("Portuguese plurals require one|other or one|many|other.");
        decimal n = Math.Abs(value);
        int visibleFractionDigits = (decimal.GetBits(value)[3] >> 16) & 0xff;
        bool one = portugal ? n == 1m && visibleFractionDigits == 0 : decimal.Truncate(n) <= 1m;
        if (one) return 0;
        bool many = visibleFractionDigits == 0 && n != 0 && n % 1000000m == 0;
        return count == 3 && many ? 1 : count - 1;
    }

    public static SmartFormatter CreateFormatter()
    {
        var formatter = Smart.CreateDefaultSmartFormat();
        // Replace in place to preserve formatter precedence and the existing plural aliases.
        int index = formatter.FormatterExtensions.FindIndex(f => f is PluralLocalizationFormatter);
        formatter.FormatterExtensions[index] = new ProjectSRegionalPluralFormatter();
        return formatter;
    }
}
