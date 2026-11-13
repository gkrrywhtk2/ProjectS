using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.SmartFormat;
using UnityEngine.ResourceManagement.AsyncOperations;

/// <summary>String Tables own copy. The generated local snapshot also works before Addressables initializes.</summary>
public static class ProjectSLocalization
{
    public const string RuntimeTable = "RuntimeUI";
    public const string FallbackResource = "Localization/ProjectSLocalizationFallbacks";
    [Serializable] public sealed class Snapshot { public int schemaVersion = 1; public Entry[] entries; }
    [Serializable] public sealed class Entry { public string table, key; public Value[] values; }
    [Serializable] public sealed class Value { public string locale, text; public bool smart; }

    static Dictionary<(string, string), Entry> snapshot;
    static uint snapshotRevision;
    public static uint SnapshotRevision => snapshotRevision;
    static readonly SmartFormatter Formatter = ProjectSRegionalPluralFormatter.CreateFormatter();
    // Some Unity/ICU combinations expose the Arabic percent glyph for neutral
    // French despite French UI using the Latin percent sign. Keep all other
    // culture formats intact and reuse a read-only copy for every label.
    static readonly CultureInfo FrenchDisplayCulture = CreateFrenchDisplayCulture();

    static CultureInfo CreateFrenchDisplayCulture()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr").Clone();
        culture.NumberFormat.PercentSymbol = "%";
        return CultureInfo.ReadOnly(culture);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => ReloadLocalSnapshot();
    public static void ReloadLocalSnapshot()
    {
        snapshot = null;
        unchecked { snapshotRevision++; }
    }

    public static string SelectedCode
    {
        get
        {
            var catalog = ProjectSLanguageCatalog.Load();
            var operation = LocalizationSettings.SelectedLocaleAsync;
            string selected = operation.IsDone && operation.Status == AsyncOperationStatus.Succeeded
                ? operation.Result?.Identifier.Code : PlayerPrefs.GetString("selected-locale", "");
            var language = catalog?.Find(selected);
            if (language?.State == ProjectSLanguageState.Released) return language.Code;
            return catalog?.ResolveDisplayLanguage(selected)?.Code
                ?? catalog?.DefaultLanguageCode ?? "en";
        }
    }

    public static CultureInfo CultureFor(string code = null)
    {
        code = UiTypographyTheme.ProfileCode(code ?? SelectedCode);
        // ICU versions may collapse es-419 to neutral Spanish (Spain). Keep the
        // language identity, but use a concrete Latin American display culture.
        if (string.Equals(code, "es-419", StringComparison.OrdinalIgnoreCase)) code = "es-MX";
        if (string.Equals(code, "fr", StringComparison.OrdinalIgnoreCase)) return FrenchDisplayCulture;
        try { return CultureInfo.GetCultureInfo(code); }
        catch (CultureNotFoundException)
        {
            return CultureInfo.GetCultureInfo(ProjectSLanguageCatalog.Load()?.DefaultLanguageCode ?? "en");
        }
    }

    public static IEnumerable<string> FallbackCodes(string code)
    {
        var catalog = ProjectSLanguageCatalog.Load();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string current = UiTypographyTheme.ProfileCode(code);
        while (!string.IsNullOrEmpty(current) && visited.Add(current))
        {
            yield return current;
            current = catalog?.Find(current)?.FallbackCode;
        }
        string defaultCode = catalog?.DefaultLanguageCode ?? "en";
        if (visited.Add(defaultCode)) yield return defaultCode;
    }

    public static string Runtime(string key, params object[] arguments) => Get(RuntimeTable, key, arguments);
    public static string RuntimeForLocale(string key, string code, params object[] arguments) =>
        GetForLocale(RuntimeTable, key, code, arguments);
    public static string Get(string table, string key, params object[] arguments) =>
        GetForLocale(table, key, SelectedCode, arguments);

    public static string GetForLocale(string table, string key, string code, params object[] arguments)
    {
        return TryGet(table, key, code, out string value, arguments) ? value : key ?? string.Empty;
    }

    public static string GetOrFallback(string table, string key, string fallback, params object[] arguments) =>
        TryGet(table, key, SelectedCode, out string value, arguments) ? value
            : Format(fallback ?? string.Empty, false, SelectedCode, arguments);

    public static bool TryGet(string table, string key, string code, out string value, params object[] arguments)
    {
        value = null;
        if (string.IsNullOrEmpty(table) || string.IsNullOrEmpty(key)) return false;
        foreach (string candidate in FallbackCodes(code))
        {
            // Never wait synchronously for an unloaded table from a label, timer or bootstrap view.
            if (LocalizationSettings.InitializationOperation.IsDone)
            {
                var locale = LocalizationSettings.AvailableLocales.GetLocale(candidate);
                if (locale != null)
                {
                    UnityEngine.Localization.Tables.StringTable loaded = null;
                    try
                    {
                        var handle = LocalizationSettings.StringDatabase.GetTableAsync(table, locale);
                        if (handle.IsDone && handle.Status == AsyncOperationStatus.Succeeded) loaded = handle.Result;
                    }
                    catch (Exception) { /* The local snapshot remains available if Addressables fails. */ }
                    var entry = loaded?.GetEntry(key);
                    if (!string.IsNullOrEmpty(entry?.LocalizedValue))
                    {
                        value = entry.GetLocalizedString(CultureFor(candidate), arguments,
                            LocalizationSettings.SelectedLocale as PseudoLocale);
                        return true;
                    }
                }
            }
            var local = FindSnapshotValue(table, key, candidate);
            if (!string.IsNullOrEmpty(local?.text))
            {
                value = Format(local.text, local.smart, candidate, arguments);
                return true;
            }
        }
        return false;
    }

    public static string Format(string text, bool smart, string code, params object[] arguments)
    {
        if (arguments == null || arguments.Length == 0) return text;
        return smart ? Formatter.Format(CultureFor(code), text, arguments)
            : string.Format(CultureFor(code), text, arguments);
    }

    static Value FindSnapshotValue(string table, string key, string code)
    {
        if (snapshot == null)
        {
            snapshot = new Dictionary<(string, string), Entry>();
            var source = Resources.Load<TextAsset>(FallbackResource);
            var data = source == null ? null : JsonUtility.FromJson<Snapshot>(source.text);
            foreach (var entry in data?.entries ?? Array.Empty<Entry>()) snapshot[(entry.table, entry.key)] = entry;
        }
        if (!snapshot.TryGetValue((table, key), out var found)) return null;
        foreach (var value in found.values ?? Array.Empty<Value>())
            if (string.Equals(value.locale, code, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }
}
