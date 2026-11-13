using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

/// <summary>Development-only language setup. Existing translations and release states are never overwritten.</summary>
public static class ProjectSAdditionalLanguagesOnboarding
{
    const string Input = "Docs/TypographyReferences/AdditionalLanguages/pilot-translations.json";
    static readonly string[] Codes = { "fr", "de", "ru", "es-419", "th", "vi" };
    static readonly string[] Names = { "français", "Deutsch", "русский", "español", "ไทย", "Tiếng Việt" };
    [Serializable] sealed class Entry { public string key; public string[] values; }
    [Serializable] sealed class Document { public Entry[] entries; }
    [MenuItem("Tools/ProjectS/Localization/Register Additional Development Languages")]
    public static void Register()
    {
        var catalog = ProjectSLanguageCatalog.Load();
        var theme = UiTypographyTheme.Current;
        if (catalog == null || theme == null) throw new InvalidOperationException("Catalog or typography theme missing.");
        var collections = LocalizationEditorSettings.GetStringTableCollections();
        foreach (var collection in collections)
        {
            string source = AssetDatabase.GetAssetPath(collection.GetTable(new LocaleIdentifier("en")));
            if (string.IsNullOrEmpty(source) || !source.EndsWith("_en.asset", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected English table path: " + source);
        }
        for (int i = 0; i < Codes.Length; i++)
        {
            string code = Codes[i], path = "Assets/_Locale/Development (" + code + ").asset";
            var existing = catalog.Find(code);
            if (existing != null && (existing.Code != code || existing.State != ProjectSLanguageState.Development))
                throw new InvalidOperationException("Existing language must remain unchanged: " + code);
            var locale = existing?.Locale ?? AssetDatabase.LoadAssetAtPath<Locale>(path);
            if (locale == null)
            {
                locale = Locale.CreateLocale(code);
                locale.LocaleName = Names[i];
                AssetDatabase.CreateAsset(locale, path);
                LocalizationEditorSettings.AddLocale(locale);
            }
            if (existing == null)
            {
                var serialized = new SerializedObject(catalog); var languages = serialized.FindProperty("languages");
                var row = languages.GetArrayElementAtIndex(languages.arraySize++);
                row.FindPropertyRelative("code").stringValue = code;
                row.FindPropertyRelative("nativeName").stringValue = Names[i];
                row.FindPropertyRelative("pickerLabel").stringValue = "";
                row.FindPropertyRelative("flagResourcePath").stringValue = "";
                row.FindPropertyRelative("localeAssetGuid").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(locale));
                row.FindPropertyRelative("state").enumValueIndex = 0;
                row.FindPropertyRelative("fallbackCode").stringValue = "en";
                row.FindPropertyRelative("rightToLeft").boolValue = false;
                var aliases = row.FindPropertyRelative("aliases"); aliases.arraySize = code == "es-419" ? 1 : 0;
                if (aliases.arraySize != 0) aliases.GetArrayElementAtIndex(0).stringValue = "es";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(catalog);
            }
            if (!theme.localeProfiles.Any(p => p.locale == code))
            {
                var profile = JsonUtility.FromJson<UiTypographyTheme.LocaleProfile>(JsonUtility.ToJson(theme.GetProfile(code == "ru" || code == "vi" ? "ja" : "en")));
                profile.locale = code; profile.allowUnregisteredRegionVariants = false;
                if (code == "th")
                {
                    TMP_FontAsset medium = LoadThai("Medium"), bold = LoadThai("Bold"), extraBold = LoadThai("ExtraBold");
                    profile.fonts.title = extraBold; profile.fonts.body = bold; profile.fonts.label = bold; profile.fonts.caption = medium;
                    foreach (var binding in profile.roleFonts) binding.font = extraBold;
                }
                theme.localeProfiles.Add(profile); EditorUtility.SetDirty(theme); AssetDatabase.SaveAssetIfDirty(theme);
            }
            foreach (var collection in collections)
            {
                if (collection.GetTable(new LocaleIdentifier(code)) != null) continue;
                string source = AssetDatabase.GetAssetPath(collection.GetTable(new LocaleIdentifier("en")));
                collection.AddNewTable(new LocaleIdentifier(code), source.Substring(0, source.Length - "_en.asset".Length) + "_" + code + ".asset");
                AssetDatabase.SaveAssetIfDirty(collection);
            }
        }
    }
    static TMP_FontAsset LoadThai(string weight) => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/UI/Typography/NotoSansThai-" + weight + " SDF.asset")
        ?? throw new InvalidOperationException("Missing Thai font: " + weight);
    [MenuItem("Tools/ProjectS/Localization/Import Additional Language Pilot")]
    public static void ImportPilot()
    {
        var document = JsonUtility.FromJson<Document>(File.ReadAllText(Input));
        if (document?.entries == null || document.entries.Select(e => e.key).Distinct().Count() != document.entries.Length)
            throw new InvalidDataException("Pilot contains duplicate keys or no entries.");
        var collection = LocalizationEditorSettings.GetStringTableCollection("ButtomUI");
        var source = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
        var tables = Codes.Select(code => (StringTable)collection.GetTable(new LocaleIdentifier(code))).ToArray();
        if (tables.Any(t => t == null)) throw new InvalidOperationException("Register all development locales first.");
        foreach (var entry in document.entries)
        {
            if (source.GetEntry(entry.key) == null || entry.values == null || entry.values.Length != Codes.Length || entry.values.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Incomplete or unknown pilot key: " + entry.key);
            for (int i = 0; i < Codes.Length; i++)
                if (!string.IsNullOrEmpty(tables[i].GetEntry(entry.key)?.LocalizedValue)
                    && tables[i].GetEntry(entry.key).LocalizedValue != entry.values[i])
                    throw new InvalidOperationException("Existing translation will not be overwritten: " + Codes[i] + "/" + entry.key);
        }
        foreach (var entry in document.entries)
        {
            var original = source.GetEntry(entry.key);
            for (int i = 0; i < Codes.Length; i++)
            {
                if (!string.IsNullOrEmpty(tables[i].GetEntry(entry.key)?.LocalizedValue)) continue;
                var added = tables[i].AddEntry(original.KeyId, entry.values[i]);
                added.IsSmart = original.IsSmart;
                EditorUtility.SetDirty(tables[i]);
            }
        }
        foreach (var table in tables) AssetDatabase.SaveAssetIfDirty(table);
    }
    [Serializable] sealed class DraftEntry { public string table, key; public string[] values; }
    [Serializable] sealed class DraftDocument { public DraftEntry[] entries; }
    [Serializable] sealed class ImportSummary { public int imported, existing; public string[] rejected; }

    [InitializeOnLoadMethod]
    static void ImportRequestedDraftAfterReload()
    {
        const string request = "Library/AdditionalLanguagesDraft.request";
        if (!File.Exists(request)) return;
        EditorApplication.delayCall += () =>
        {
            if (!File.Exists(request)) return;
            File.Delete(request);
            try { ImportDrafts(); }
            catch (Exception error)
            {
                Directory.CreateDirectory("Logs/AdditionalLanguages");
                File.WriteAllText("Logs/AdditionalLanguages/import-error.txt", error.ToString());
                Debug.LogException(error);
            }
        };
    }

    [MenuItem("Tools/ProjectS/Localization/Import Additional Language Drafts")]
    public static void ImportDrafts()
    {
        const string input = "Logs/AdditionalLanguages/drafts.json";
        const string output = "Logs/AdditionalLanguages/import-result.json";
        var document = JsonUtility.FromJson<DraftDocument>(File.ReadAllText(input));
        if (document?.entries == null || document.entries.Any(e => e == null)
            || document.entries.Select(e => (e.table, e.key)).Distinct().Count() != document.entries.Length)
            throw new InvalidDataException("Missing, invalid, or duplicate draft entries.");
        var collections = LocalizationEditorSettings.GetStringTableCollections().ToDictionary(c => c.TableCollectionName);
        var rejected = new System.Collections.Generic.List<string>();
        var pending = new System.Collections.Generic.List<(StringTable table, StringTableEntry original, string value)>();
        int existing = 0;
        foreach (var row in document.entries)
        {
            if (!collections.TryGetValue(row.table, out var collection) || row.values == null || row.values.Length != Codes.Length)
                throw new InvalidDataException("Unknown table or incorrect language count: " + row.table + "/" + row.key);
            var original = ((StringTable)collection.GetTable(new LocaleIdentifier("en")))?.GetEntry(row.key)
                ?? throw new InvalidDataException("Unknown English key: " + row.table + "/" + row.key);
            if (!ProjectSLocalizationFormatValidator.TryGetArgumentContract(original.LocalizedValue, original.IsSmart, out var expected, out var sourceError))
                throw new InvalidDataException("Invalid source format: " + row.table + "/" + row.key + " " + sourceError);
            for (int i = 0; i < Codes.Length; i++)
            {
                string value = row.values[i];
                if (string.IsNullOrWhiteSpace(value)) continue;
                var language = ProjectSLanguageCatalog.Load().Find(Codes[i]);
                if (language == null || language.State != ProjectSLanguageState.Development)
                    throw new InvalidOperationException("Draft import requires development-only locale: " + Codes[i]);
                var table = (StringTable)collection.GetTable(new LocaleIdentifier(Codes[i]));
                if (table == null) throw new InvalidOperationException("Missing table: " + row.table + "/" + Codes[i]);
                if (!string.IsNullOrWhiteSpace(table.GetEntry(original.KeyId)?.LocalizedValue)) { existing++; continue; }
                bool valid = ProjectSLocalizationFormatValidator.TryGetArgumentContract(value, original.IsSmart, out var actual, out var error)
                    && expected.SetEquals(actual) && ProjectSLocalizationFormatValidator.GetRichTextErrors(value).Count == 0;
                if (!valid) { rejected.Add(Codes[i] + ":" + row.table + "/" + row.key + " " + error); continue; }
                pending.Add((table, original, value));
            }
        }
        foreach (var item in pending)
        {
            var entry = item.table.AddEntry(item.original.KeyId, item.value);
            entry.IsSmart = item.original.IsSmart;
            EditorUtility.SetDirty(item.table);
        }
        foreach (var table in pending.Select(p => p.table).Distinct()) AssetDatabase.SaveAssetIfDirty(table);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        File.WriteAllText(output, JsonUtility.ToJson(new ImportSummary { imported = pending.Count, existing = existing, rejected = rejected.ToArray() }, true));
    }

    [Serializable] sealed class Correction { public string table, key; public string[] expected, values; }
    [Serializable] sealed class Corrections { public Correction[] entries; }
    [MenuItem("Tools/ProjectS/Localization/Apply Reviewed Additional-Language Corrections")]
    public static void ApplyReviewedCorrections()
    {
        const string input = "Logs/AdditionalLanguages/reviewed-corrections.json";
        var data = JsonUtility.FromJson<Corrections>(File.ReadAllText(input));
        var collections = LocalizationEditorSettings.GetStringTableCollections().ToDictionary(c => c.TableCollectionName);
        var pending = new System.Collections.Generic.List<(StringTable table, StringTableEntry entry, string value)>();
        var conflicts = new System.Collections.Generic.List<string>();
        if (data?.entries == null) throw new InvalidDataException("No reviewed corrections.");
        foreach (var row in data.entries)
        {
            if (!collections.TryGetValue(row.table, out var collection) || row.values?.Length != Codes.Length || row.expected?.Length != Codes.Length)
                throw new InvalidDataException("Invalid correction: " + row.table + "/" + row.key);
            var original = ((StringTable)collection.GetTable(new LocaleIdentifier("en"))).GetEntry(row.key)
                ?? throw new InvalidDataException("Unknown key: " + row.table + "/" + row.key);
            if (!ProjectSLocalizationFormatValidator.TryGetArgumentContract(original.LocalizedValue, original.IsSmart, out var expectedArguments, out var error))
                throw new InvalidDataException("Invalid source: " + error);
            for (int i = 0; i < Codes.Length; i++)
            {
                if (row.values[i] == row.expected[i]) continue;
                if (ProjectSLanguageCatalog.Load().Find(Codes[i])?.State != ProjectSLanguageState.Development)
                    throw new InvalidOperationException("Reviewed correction requires Development state: " + Codes[i]);
                var table = (StringTable)collection.GetTable(new LocaleIdentifier(Codes[i]));
                var entry = table.GetEntry(original.KeyId);
                if (entry == null || entry.LocalizedValue != row.expected[i])
                { conflicts.Add(Codes[i] + ":" + row.table + "/" + row.key); continue; }
                if (!ProjectSLocalizationFormatValidator.TryGetArgumentContract(row.values[i], original.IsSmart, out var args, out error)
                    || !expectedArguments.SetEquals(args) || ProjectSLocalizationFormatValidator.GetRichTextErrors(row.values[i]).Count != 0)
                    throw new InvalidDataException("Invalid reviewed format: " + Codes[i] + "/" + row.key + " " + error);
                pending.Add((table, entry, row.values[i]));
            }
        }
        foreach (var edit in pending) { edit.entry.Value = edit.value; EditorUtility.SetDirty(edit.table); }
        foreach (var table in pending.Select(p => p.table).Distinct()) AssetDatabase.SaveAssetIfDirty(table);
        File.WriteAllText("Logs/AdditionalLanguages/reviewed-corrections-result.json",
            JsonUtility.ToJson(new ImportSummary { imported = pending.Count, existing = conflicts.Count, rejected = conflicts.ToArray() }, true));
    }

}

// The menu also supports a one-shot editor import request.
