using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public enum ProjectSLanguageState
{
    Development,
    Released
}

[Serializable]
public sealed class ProjectSLanguageDefinition
{
    [SerializeField] string code;
    [SerializeField] string nativeName;
    [SerializeField] string pickerLabel;
    [SerializeField] string flagResourcePath;
    [SerializeField, Tooltip("Unity Locale asset GUID. Stored without a direct asset dependency to avoid duplicating Addressable Locales in Resources.")]
    string localeAssetGuid;
    [SerializeField] ProjectSLanguageState state;
    [SerializeField] string fallbackCode;
    [SerializeField] List<string> aliases = new();
    [SerializeField] bool rightToLeft;

    public string Code => code;
    public string NativeName => nativeName;
    public string PickerLabel => string.IsNullOrEmpty(pickerLabel) ? nativeName : pickerLabel;
    public string FlagResourcePath => flagResourcePath;
    public string LocaleAssetGuid => localeAssetGuid;
    public Locale Locale
    {
        get
        {
#if UNITY_EDITOR
            return string.IsNullOrWhiteSpace(localeAssetGuid) ? null : UnityEditor.AssetDatabase.LoadAssetAtPath<Locale>(
                UnityEditor.AssetDatabase.GUIDToAssetPath(localeAssetGuid));
#else
            return LocalizationSettings.AvailableLocales.GetLocale(code);
#endif
        }
    }
    public ProjectSLanguageState State => state;
    public string FallbackCode => fallbackCode;
    public IReadOnlyList<string> Aliases => aliases;
    public bool RightToLeft => rightToLeft;

    internal bool Matches(string value)
    {
        if (string.Equals(code, value, StringComparison.OrdinalIgnoreCase)) return true;
        if (aliases == null) return false;
        foreach (string alias in aliases)
            if (string.Equals(alias, value, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

/// <summary>
/// Authoritative client language inventory. Locale assets and string tables remain
/// owned by Unity Localization; this asset defines their release and selection policy.
/// </summary>
[CreateAssetMenu(menuName = "ProjectS/Localization/Language Catalog", fileName = "ProjectSLanguageCatalog")]
public sealed class ProjectSLanguageCatalog : ScriptableObject
{
    public const string ResourcePath = "Localization/ProjectSLanguageCatalog";
    public const string AssetPath = "Assets/Resources/Localization/ProjectSLanguageCatalog.asset";

    [SerializeField] string defaultLanguageCode = "en";
    [SerializeField] List<ProjectSLanguageDefinition> languages = new();

    public string DefaultLanguageCode => defaultLanguageCode;
    public IReadOnlyList<ProjectSLanguageDefinition> Languages => languages;

    static ProjectSLanguageCatalog cached;
    public static ProjectSLanguageCatalog Load() => cached != null ? cached : cached = Resources.Load<ProjectSLanguageCatalog>(ResourcePath);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache() => cached = null;

    public ProjectSLanguageDefinition Find(string code)
    {
        if (string.IsNullOrWhiteSpace(code) || languages == null) return null;
        string requested = code.Trim();
        foreach (ProjectSLanguageDefinition language in languages)
            if (language != null && language.Matches(requested)) return language;
        return null;
    }

    /// <summary>Canonicalize only released languages; development entries are not selectable.</summary>
    public string GetReleasedCode(string code)
    {
        ProjectSLanguageDefinition language = Find(code);
        return language?.State == ProjectSLanguageState.Released ? language.Code : null;
    }

    /// <summary>
    /// Resolve a display language without changing the player's saved preference.
    /// Script/region variants are matched only by an explicit code or alias.
    /// </summary>
    public ProjectSLanguageDefinition ResolveDisplayLanguage(string preferredCode)
    {
        ProjectSLanguageDefinition language = Find(preferredCode);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (language != null && visited.Add(language.Code ?? string.Empty))
        {
            if (language.State == ProjectSLanguageState.Released && language.Locale != null) return language;
            language = Find(language.FallbackCode);
        }
        language = Find(defaultLanguageCode);
        return language?.State == ProjectSLanguageState.Released && language.Locale != null ? language : null;
    }

    /// <summary>Configuration diagnostics are read-only and shared with editor/build validation.</summary>
    public IEnumerable<string> GetConfigurationErrors()
    {
        if (languages == null || languages.Count == 0)
        {
            yield return "The language catalog has no languages.";
            yield break;
        }
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProjectSLanguageDefinition language in languages)
        {
            if (language == null)
            {
                yield return "The language catalog contains a null entry.";
                continue;
            }
            if (string.IsNullOrWhiteSpace(language.Code) || language.Code != language.Code.Trim())
            {
                yield return "Every language must have a nonempty code without surrounding whitespace.";
                continue;
            }
            if (!codes.Add(language.Code)) yield return $"Duplicate language code '{language.Code}'.";
            if (names.TryGetValue(language.Code, out string previous))
                yield return $"Language code '{language.Code}' conflicts with the code/alias of '{previous}'.";
            else names.Add(language.Code, language.Code);
            if (string.IsNullOrWhiteSpace(language.NativeName))
                yield return $"Language '{language.Code}' requires a native display name.";
            if (!Enum.IsDefined(typeof(ProjectSLanguageState), language.State))
                yield return $"Language '{language.Code}' has an invalid release state.";
            if (language.Locale == null)
                yield return $"Language '{language.Code}' requires a Unity Locale asset.";
            else if (!string.Equals(language.Code, language.Locale.Identifier.Code, StringComparison.OrdinalIgnoreCase))
                yield return $"Language '{language.Code}' does not match Locale '{language.Locale.Identifier.Code}'.";
            if (language.Aliases == null) continue;
            foreach (string alias in language.Aliases)
            {
                if (string.IsNullOrWhiteSpace(alias) || alias != alias.Trim())
                    yield return $"Language '{language.Code}' contains an empty or untrimmed alias.";
                else if (names.TryGetValue(alias, out previous))
                    yield return $"Alias '{alias}' for '{language.Code}' conflicts with '{previous}'.";
                else names.Add(alias, language.Code);
            }
        }
        ProjectSLanguageDefinition defaultLanguage = Find(defaultLanguageCode);
        if (defaultLanguage == null || defaultLanguage.State != ProjectSLanguageState.Released
            || !string.Equals(defaultLanguage.Code, defaultLanguageCode, StringComparison.Ordinal))
            yield return "The default language must be the canonical code of a released catalog entry.";
        foreach (ProjectSLanguageDefinition language in languages)
        {
            if (language == null || string.IsNullOrWhiteSpace(language.Code)) continue;
            if (language.Code != defaultLanguageCode && string.IsNullOrWhiteSpace(language.FallbackCode))
                yield return $"Language '{language.Code}' requires an explicit fallback language.";
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { language.Code };
            ProjectSLanguageDefinition current = language;
            while (!string.IsNullOrWhiteSpace(current.FallbackCode))
            {
                ProjectSLanguageDefinition next = Find(current.FallbackCode);
                if (next == null || !string.Equals(next.Code, current.FallbackCode, StringComparison.Ordinal))
                {
                    yield return $"Language '{current.Code}' references unknown/noncanonical fallback '{current.FallbackCode}'.";
                    break;
                }
                if (!visited.Add(next.Code))
                {
                    yield return $"Language '{language.Code}' has a fallback cycle containing '{next.Code}'.";
                    break;
                }
                if (current.State == ProjectSLanguageState.Released && next.State != ProjectSLanguageState.Released)
                    yield return $"Released language '{current.Code}' cannot fall back to development language '{next.Code}'.";
                current = next;
            }
        }
    }
}
