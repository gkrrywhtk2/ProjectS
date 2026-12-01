using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chooses the display language for a profile that has never stored one (first run).
/// Priority: this device's earlier in-app choice, then the device language, then the
/// server's IP-derived country, then the catalog default. The result is always a
/// released catalog language. Callers must only use it while the profile language is
/// empty; a stored language is never re-evaluated.
/// </summary>
public static class ProjectSInitialLanguageResolver
{
    public const string LocalePreferenceKey = "selected-locale";

    static readonly HashSet<string> PortugalCountries = new(StringComparer.Ordinal)
    {
        "PT", "AO", "MZ", "CV", "GW", "ST", "TL"
    };

    static readonly Dictionary<string, string> CountryLanguages = BuildCountryLanguages();

    /// <summary>Entry point for the startup flow. <paramref name="countryCode"/> comes from the login response.</summary>
    public static string ResolveForNewProfile(string countryCode)
    {
        ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
        string saved = catalog?.GetReleasedCode(PlayerPrefs.GetString(LocalePreferenceKey, ""));
        if (saved != null) return saved;
        return Resolve(catalog, Application.systemLanguage, CurrentCultureName(), countryCode);
    }

    /// <summary>Pure resolver used by tests. Never returns null.</summary>
    public static string Resolve(ProjectSLanguageCatalog catalog, SystemLanguage systemLanguage,
        string cultureName, string countryCode)
    {
        string country = NormalizeCountry(countryCode);
        string code = FromSystemLanguage(catalog, systemLanguage, cultureName, country)
            ?? FromCountry(catalog, country);
        return code ?? catalog?.DefaultLanguageCode ?? "en";
    }

    static string FromSystemLanguage(ProjectSLanguageCatalog catalog, SystemLanguage language,
        string cultureName, string country)
    {
        switch (language)
        {
            case SystemLanguage.Korean: return Released(catalog, "ko");
            case SystemLanguage.Japanese: return Released(catalog, "ja");
            case SystemLanguage.French: return Released(catalog, "fr");
            case SystemLanguage.German: return Released(catalog, "de");
            case SystemLanguage.Russian: return Released(catalog, "ru");
            case SystemLanguage.Thai: return Released(catalog, "th");
            case SystemLanguage.Vietnamese: return Released(catalog, "vi");
            case SystemLanguage.English: return Released(catalog, "en");
            // Latin American Spanish is the only released Spanish, including for Spain.
            case SystemLanguage.Spanish: return Released(catalog, "es-419");
            case SystemLanguage.Portuguese:
                string region = PortugueseRegion(cultureName) ?? country;
                return Released(catalog, region != null && PortugalCountries.Contains(region) ? "pt-PT" : "pt-BR");
            default: return null;
        }
    }

    static string FromCountry(ProjectSLanguageCatalog catalog, string country)
    {
        return country != null && CountryLanguages.TryGetValue(country, out string code)
            ? Released(catalog, code) : null;
    }

    static string Released(ProjectSLanguageCatalog catalog, string code) => catalog?.GetReleasedCode(code);

    // The culture only refines Portuguese (pt-PT vs pt-BR). Its base language is not
    // trusted because some player configurations report a fixed default culture.
    static string PortugueseRegion(string cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName)) return null;
        string[] parts = cultureName.Trim().Replace('_', '-').Split('-');
        if (parts.Length < 2 || !string.Equals(parts[0], "pt", StringComparison.OrdinalIgnoreCase)) return null;
        return NormalizeCountry(parts[parts.Length - 1]);
    }

    static string CurrentCultureName()
    {
        try { return System.Globalization.CultureInfo.CurrentUICulture?.Name; }
        catch (Exception) { return null; }
    }

    static string NormalizeCountry(string countryCode)
    {
        if (string.IsNullOrWhiteSpace(countryCode)) return null;
        string value = countryCode.Trim().ToUpperInvariant();
        return value.Length == 2 && value[0] >= 'A' && value[0] <= 'Z' && value[1] >= 'A' && value[1] <= 'Z'
            ? value : null;
    }

    static Dictionary<string, string> BuildCountryLanguages()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string language, string countries)
        {
            foreach (string country in countries.Split(' ')) map[country] = language;
        }
        Add("ko", "KR");
        Add("ja", "JP");
        Add("pt-BR", "BR");
        Add("pt-PT", "PT AO MZ");
        Add("fr", "FR BE LU MC SN CI ML BF NE TG BJ GA CG CD MG");
        Add("de", "DE AT LI");
        Add("ru", "RU BY");
        Add("th", "TH");
        Add("vi", "VN");
        Add("es-419", "ES MX AR CL CO PE VE EC GT CU BO DO HN PY SV NI CR PA UY PR");
        return map;
    }
}
