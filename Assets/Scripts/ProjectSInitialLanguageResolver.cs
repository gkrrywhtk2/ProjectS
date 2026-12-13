using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chooses the display language for a profile that has never stored one (first run).
/// Priority: an explicit language-button choice on this device, then the device
/// language and culture, then the catalog default. The result is always a released
/// catalog language. Callers must only use it while the profile language is empty;
/// a stored language is never re-evaluated.
/// </summary>
public static class ProjectSInitialLanguageResolver
{
    // Unity's PlayerPrefLocaleSelector and ProjectSLocalization use this key for the
    // currently displayed locale. It can contain an automatic choice, so it is not a
    // reliable record of an explicit user preference.
    public const string LocalePreferenceKey = "selected-locale";
    public const string ExplicitLocalePreferenceKey = "project_s.explicit-locale";

    static readonly HashSet<string> PortugalCountries = new(StringComparer.Ordinal)
    {
        "PT", "AO", "MZ", "CV", "GW", "ST", "TL"
    };

    /// <summary>Entry point for startup when the server profile has no saved language.</summary>
    public static string ResolveForNewProfile()
    {
        ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
#if UNITY_EDITOR
        if (EditorFirstLaunchTest.Active)
            return Resolve(catalog, Application.systemLanguage, CurrentCultureName());
#endif
        string explicitChoice = catalog?.GetReleasedCode(PlayerPrefs.GetString(ExplicitLocalePreferenceKey, ""));
        if (explicitChoice != null) return explicitChoice;
        return Resolve(catalog, Application.systemLanguage, CurrentCultureName());
    }

    /// <summary>Pure resolver used by tests. Never returns null.</summary>
    public static string Resolve(ProjectSLanguageCatalog catalog, SystemLanguage systemLanguage, string cultureName)
    {
        string code = FromSystemLanguage(catalog, systemLanguage, cultureName);
        return code ?? catalog?.DefaultLanguageCode ?? "en";
    }

    static string FromSystemLanguage(ProjectSLanguageCatalog catalog, SystemLanguage language, string cultureName)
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
                string region = PortugueseRegion(cultureName);
                return Released(catalog, region != null && PortugalCountries.Contains(region) ? "pt-PT" : "pt-BR");
            default: return null;
        }
    }

    static string Released(ProjectSLanguageCatalog catalog, string code) => catalog?.GetReleasedCode(code);

    // The culture only refines Portuguese (pt-PT vs pt-BR). Its base language is not
    // trusted because some player configurations report a fixed default culture.
    static string PortugueseRegion(string cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName)) return null;
        string[] parts = cultureName.Trim().Replace('_', '-').Split('-');
        if (parts.Length < 2 || !string.Equals(parts[0], "pt", StringComparison.OrdinalIgnoreCase)) return null;
        return NormalizeRegion(parts[parts.Length - 1]);
    }

    static string CurrentCultureName()
    {
        try { return System.Globalization.CultureInfo.CurrentUICulture?.Name; }
        catch (Exception) { return null; }
    }

    static string NormalizeRegion(string regionCode)
    {
        if (string.IsNullOrWhiteSpace(regionCode)) return null;
        string value = regionCode.Trim().ToUpperInvariant();
        return value.Length == 2 && value[0] >= 'A' && value[0] <= 'Z' && value[1] >= 'A' && value[1] <= 'Z'
            ? value : null;
    }
}
