using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using Object = UnityEngine.Object;

/// <summary>Reports localization defects without repairing, saving, or opening project assets.</summary>
public static class ProjectSLocalizationValidator
{
    static readonly FieldInfo CollectionTables = typeof(LocalizationTableCollection)
        .GetField("m_Tables", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly Regex SerializedId = new(@"^  - m_Id:[ \t]*(-?\d+)[ \t]*\r?$", RegexOptions.Multiline);
    static readonly Regex SerializedKey = new(@"^    m_Key:[ \t]*(.*)\r?$", RegexOptions.Multiline);

    public static ProjectSLocalizationValidationReport Validate(ProjectSLanguageCatalog catalog = null,
        bool includeReferences = true)
    {
        catalog ??= ProjectSLanguageCatalog.Load();
        // The editor registry is the primary inventory. Also include malformed
        // collection assets which the registry may have rejected during import.
        var collections = LocalizationEditorSettings.GetStringTableCollections()
            .Concat(FindAssets<StringTableCollection>()).Where(value => value != null)
            .Distinct().OrderBy(AssetDatabase.GetAssetPath, StringComparer.Ordinal).ToArray();
        var assetTableSharedData = new HashSet<SharedTableData>(LocalizationEditorSettings.GetAssetTableCollections()
            .Where(value => value != null && value.SharedData != null).Select(value => value.SharedData));
        var report = ValidateSnapshot(catalog, collections, AddressableAssetSettingsDefaultObject.GetSettings(false),
            FindAssets<StringTable>(), FindAssets<SharedTableData>().Where(value => !assetTableSharedData.Contains(value)).ToArray());
        ProjectSLocalizationFormatValidator.Validate(report, collections, catalog);
        var theme = UiTypographyTheme.Current;
        if (theme == null)
            report.Add(ProjectSLocalizationValidationSeverity.Error, "TYPOGRAPHY_THEME_MISSING", "The approved typography theme is missing.");
        else
            foreach (string error in theme.GetConfigurationErrors(catalog))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "TYPOGRAPHY_PROFILE_INVALID", error,
                    AssetDatabase.GetAssetPath(theme));
        foreach (string error in ProjectSLocalizationContentBuilder.GetGeneratedDataErrors(catalog))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "GENERATED_LOCALIZATION_STALE", error,
                ProjectSLocalizationContentBuilder.SnapshotPath);
        if (includeReferences) ProjectSLocalizationReferenceValidator.Validate(report, catalog, collections);
        return report;
    }

    /// <summary>
    /// StringTables/Tables getters in Localization 1.5 remove broken references
    /// and mark the collection dirty. Read the serialized backing list instead.
    /// Null references remain in the result so validation can report them.
    /// </summary>
    public static IReadOnlyList<StringTable> GetTablesWithoutRepair(StringTableCollection collection) =>
        ReadTableReferences(collection).Select(table => table as StringTable).ToArray();

    // A supplied asset inventory lets tests use their own persisted fixtures and
    // Addressables settings without replacing or modifying the project's defaults.
    internal static ProjectSLocalizationValidationReport ValidateSnapshot(ProjectSLanguageCatalog catalog,
        IReadOnlyList<StringTableCollection> collections, AddressableAssetSettings addressables,
        IReadOnlyList<StringTable> allTables, IReadOnlyList<SharedTableData> allSharedData)
    {
        var report = new ProjectSLocalizationValidationReport
        {
            collectionCount = collections.Count,
            tableCount = allTables.Count(value => value != null)
        };
        if (catalog == null)
        {
            report.Add(ProjectSLocalizationValidationSeverity.Error, "CATALOG_MISSING",
                "Create the language catalog before validating release coverage.", ProjectSLanguageCatalog.AssetPath);
            return report;
        }
        foreach (string error in catalog.GetConfigurationErrors())
            report.Add(ProjectSLocalizationValidationSeverity.Error, "CATALOG_INVALID", error, AssetDatabase.GetAssetPath(catalog));
        var languages = (catalog.Languages ?? Array.Empty<ProjectSLanguageDefinition>())
            .Where(value => value != null && !string.IsNullOrWhiteSpace(value.Code)).ToArray();
        report.localeCount = languages.Length;
        if (languages.Any(value => !string.IsNullOrWhiteSpace(value.FallbackCode)))
            report.Add(ProjectSLocalizationValidationSeverity.Info, "FALLBACK_SCOPE_INFO",
                "Catalog fallback selects a display language; it does not enable Unity's per-entry fallback. Released translations are checked without masking missing entries.",
                AssetDatabase.GetAssetPath(catalog));
        if (addressables == null)
            report.Add(ProjectSLocalizationValidationSeverity.Error, "ADDRESSABLE_SETTINGS_MISSING",
                "Localization requires Addressables settings; validation does not create them.");
        foreach (ProjectSLanguageDefinition language in languages)
        {
            if (language.Locale == null) continue; // The catalog diagnostic already identifies this defect.
            ValidateAddressable(report, addressables, language.Locale, language.Locale.LocaleName,
                "Locale", Severity(language), false);
        }

        var usedSharedData = new HashSet<SharedTableData>();
        var linkedTables = new HashSet<StringTable>();
        var collectionNames = new HashSet<string>(StringComparer.Ordinal);
        var collectionGuids = new HashSet<Guid>();
        foreach (StringTableCollection collection in collections)
        {
            if (collection == null) continue;
            string path = AssetDatabase.GetAssetPath(collection);
            SharedTableData shared = collection.SharedData;
            if (shared == null)
            {
                report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_SHARED_DATA_MISSING",
                    "String Table Collection has no SharedTableData reference.", path);
                continue;
            }
            string sharedPath = AssetDatabase.GetAssetPath(shared);
            if (!usedSharedData.Add(shared))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_DATA_MULTIPLE_COLLECTIONS",
                    $"SharedTableData '{shared.name}' is referenced by multiple collections.", path);
            if (string.IsNullOrWhiteSpace(shared.TableCollectionName) || !collectionNames.Add(shared.TableCollectionName))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_NAME_INVALID",
                    $"Collection name '{shared.TableCollectionName}' is empty or duplicated.", sharedPath);
            if (shared.TableCollectionNameGuid == Guid.Empty || !collectionGuids.Add(shared.TableCollectionNameGuid))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_GUID_INVALID",
                    "Collection GUID is empty or duplicated.", sharedPath);
            string actualGuid = AssetDatabase.AssetPathToGUID(sharedPath);
            if (Guid.TryParse(actualGuid, out Guid assetGuid) && shared.TableCollectionNameGuid != assetGuid)
                report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_DATA_GUID_MISMATCH",
                    "SharedTableData collection GUID must match its persistent asset GUID.", sharedPath);
            ValidateAddressable(report, addressables, shared, null, null, ProjectSLocalizationValidationSeverity.Error, true);

            report.keyCount += shared.Entries.Count;
            ValidateSharedEntries(report, shared);
            var sharedIds = new HashSet<long>(shared.Entries.Where(value => value != null).Select(value => value.Id));
            var references = ReadTableReferences(collection);
            if (CollectionTables == null)
                report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_SERIALIZATION_UNSUPPORTED",
                    "The installed Localization package changed its serialized table list; update the read-only validator.", path);
            var tablesByLocale = new Dictionary<string, List<StringTable>>(StringComparer.OrdinalIgnoreCase);
            foreach (LocalizationTable reference in references)
            {
                if (reference == null)
                {
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_TABLE_REFERENCE_MISSING",
                        "Collection contains a missing/broken table reference. It has been left unchanged.", path);
                    continue;
                }
                if (reference is not StringTable table)
                {
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "COLLECTION_TABLE_TYPE_INVALID",
                        "String Table Collection references an asset which is not a StringTable.", path);
                    continue;
                }
                string tablePath = AssetDatabase.GetAssetPath(table);
                if (!linkedTables.Add(table))
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_MULTIPLE_COLLECTION_LINKS",
                        "StringTable is referenced more than once or by multiple collections.", tablePath);
                if (table.SharedData != shared)
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_SHARED_DATA_MISMATCH",
                        "StringTable and its collection reference different SharedTableData assets.", tablePath);
                string code = table.LocaleIdentifier.Code;
                if (string.IsNullOrWhiteSpace(code))
                {
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_LOCALE_MISSING",
                        "StringTable has no locale code.", tablePath);
                    continue;
                }
                if (!tablesByLocale.TryGetValue(code, out List<StringTable> sameLocale))
                    tablesByLocale.Add(code, sameLocale = new List<StringTable>());
                sameLocale.Add(table);
                ProjectSLanguageDefinition language = languages.FirstOrDefault(value =>
                    string.Equals(value.Code, code, StringComparison.OrdinalIgnoreCase));
                if (language == null)
                    report.Add(ProjectSLocalizationValidationSeverity.Warning, "TABLE_LOCALE_NOT_IN_CATALOG",
                        $"Table locale '{code}' is not declared in the language catalog.", tablePath);
                else if (language.Code != code)
                    report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_LOCALE_NONCANONICAL",
                        $"Table locale '{code}' must use the catalog's canonical code '{language.Code}'.", tablePath);
                ValidateAddressable(report, addressables, table,
                    shared.TableCollectionName + "_" + (language?.Code ?? code), "Locale-" + (language?.Code ?? code),
                    language != null ? Severity(language) : ProjectSLocalizationValidationSeverity.Warning, false);
                ValidateTableEntries(report, table, sharedIds);
            }
            foreach (var pair in tablesByLocale.Where(pair => pair.Value.Count > 1))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_LOCALE_DUPLICATED",
                    $"Collection '{shared.TableCollectionName}' has {pair.Value.Count} tables for locale '{pair.Key}'.", path);
            foreach (ProjectSLanguageDefinition language in languages)
            {
                if (!tablesByLocale.TryGetValue(language.Code, out List<StringTable> localizedTables) || localizedTables.Count == 0)
                {
                    report.Add(Severity(language), "TABLE_LOCALE_MISSING",
                        $"Collection '{shared.TableCollectionName}' has no '{language.Code}' table ({language.State}).", path);
                    continue;
                }
                foreach (StringTable table in localizedTables)
                    ValidateCoverage(report, shared, table, language);
            }
        }
        foreach (StringTable table in allTables.Where(value => value != null))
        {
            var raw = ReadRawEntries(table);
            report.translationCount += raw.Count > 0 ? raw.Count : table.Values.Count;
            if (!linkedTables.Contains(table))
                report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_ORPHAN",
                    "StringTable asset is not linked from a String Table Collection.", AssetDatabase.GetAssetPath(table));
        }
        foreach (SharedTableData shared in allSharedData.Where(value => value != null && !usedSharedData.Contains(value)))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_DATA_ORPHAN",
                "SharedTableData asset is not linked from a String Table Collection.", AssetDatabase.GetAssetPath(shared));
        return report;
    }

    static void ValidateSharedEntries(ProjectSLocalizationValidationReport report, SharedTableData shared)
    {
        string path = AssetDatabase.GetAssetPath(shared);
        var entries = shared.Entries.Where(value => value != null).ToArray();
        foreach (var duplicate in entries.GroupBy(value => value.Id).Where(group => group.Count() > 1))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_ID_DUPLICATE",
                $"Shared key ID {duplicate.Key} occurs more than once.", path);
        foreach (var duplicate in entries.GroupBy(value => value.Key, StringComparer.Ordinal).Where(group => group.Count() > 1))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_KEY_DUPLICATE",
                $"Shared key '{duplicate.Key}' occurs more than once.", path);
        if (entries.Length != shared.Entries.Count)
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_ENTRY_NULL", "Shared key list contains a null entry.", path);
        foreach (var entry in entries.Where(value => value.Id == SharedTableData.EmptyId || string.IsNullOrWhiteSpace(value.Key)))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SHARED_ENTRY_INVALID",
                $"Shared key '{entry.Key}' has an empty key or reserved zero ID.", path);
        ValidateRawDuplicates(report, shared, true);
    }

    static void ValidateTableEntries(ProjectSLocalizationValidationReport report, StringTable table, HashSet<long> sharedIds)
    {
        ValidateRawDuplicates(report, table, false);
        var ids = ReadRawEntries(table).Select(value => value.Id).Concat(table.Values.Select(value => value.KeyId)).Distinct();
        foreach (long id in ids.Where(id => !sharedIds.Contains(id)))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "TABLE_ENTRY_ORPHAN",
                $"Table entry {id} does not exist in its collection's shared key list.", AssetDatabase.GetAssetPath(table));
    }

    static void ValidateCoverage(ProjectSLocalizationValidationReport report, SharedTableData shared, StringTable table,
        ProjectSLanguageDefinition language)
    {
        foreach (var key in shared.Entries.Where(value => value != null))
        {
            StringTableEntry entry = table.GetEntry(key.Id);
            if (entry == null)
                report.Add(Severity(language), "TRANSLATION_MISSING",
                    $"'{shared.TableCollectionName}/{key.Key}' has no '{language.Code}' translation ({language.State}).",
                    AssetDatabase.GetAssetPath(table));
            else if (string.IsNullOrWhiteSpace(entry.LocalizedValue))
                report.Add(Severity(language), "TRANSLATION_EMPTY",
                    $"'{shared.TableCollectionName}/{key.Key}' has a blank '{language.Code}' translation ({language.State}).",
                    AssetDatabase.GetAssetPath(table));
        }
    }

    static void ValidateAddressable(ProjectSLocalizationValidationReport report, AddressableAssetSettings settings,
        Object asset, string expectedAddress, string requiredLabel, ProjectSLocalizationValidationSeverity severity, bool shared)
    {
        if (settings == null || asset == null) return;
        string path = AssetDatabase.GetAssetPath(asset);
        AddressableAssetEntry entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
        if (entry == null)
        {
            report.Add(severity, "ADDRESSABLE_ASSET_MISSING", $"'{asset.name}' is not explicitly registered in Addressables.", path);
            return;
        }
        if (string.IsNullOrWhiteSpace(entry.address) || (expectedAddress != null && entry.address != expectedAddress))
            report.Add(severity, "ADDRESSABLE_ADDRESS_INVALID",
                expectedAddress == null ? "Addressable asset has no address." : $"Address must be '{expectedAddress}', found '{entry.address}'.", path);
        if (settings.groups.Where(group => group != null).SelectMany(group => group.entries)
            .Any(other => other != entry && other.address == entry.address))
            report.Add(severity, "ADDRESSABLE_ADDRESS_DUPLICATE", $"Address '{entry.address}' is used by multiple assets.", path);
        if (requiredLabel != null && (!entry.labels.Contains(requiredLabel) || !settings.GetLabels().Contains(requiredLabel)))
            report.Add(severity, "ADDRESSABLE_LABEL_MISSING", $"Addressable asset requires the '{requiredLabel}' label.", path);
        if ((requiredLabel?.StartsWith("Locale-", StringComparison.Ordinal) == true || shared)
            && entry.labels.Any(label => label.StartsWith("Locale-", StringComparison.Ordinal) && label != requiredLabel))
            report.Add(severity, "ADDRESSABLE_LOCALE_LABEL_INVALID", "Asset has a locale label which does not match its table locale.", path);
        BundledAssetGroupSchema bundle = entry.parentGroup != null ? entry.parentGroup.GetSchema<BundledAssetGroupSchema>() : null;
        if (bundle == null || !bundle.IncludeInBuild)
            report.Add(severity, "ADDRESSABLE_GROUP_EXCLUDED", "Asset's group has no enabled BundledAssetGroupSchema IncludeInBuild setting.", path);
        else if (!bundle.IncludeGUIDInCatalog || (requiredLabel != null && !bundle.IncludeLabelsInCatalog)
            || (expectedAddress != null && !bundle.IncludeAddressInCatalog))
            report.Add(severity, "ADDRESSABLE_CATALOG_LOOKUP_DISABLED", "Group catalog settings exclude required GUID, label, or address lookups.", path);
    }

    static ProjectSLocalizationValidationSeverity Severity(ProjectSLanguageDefinition language) =>
        language.State == ProjectSLanguageState.Released ? ProjectSLocalizationValidationSeverity.Error : ProjectSLocalizationValidationSeverity.Warning;

    static IReadOnlyList<LocalizationTable> ReadTableReferences(StringTableCollection collection)
    {
        if (collection == null || CollectionTables == null) return Array.Empty<LocalizationTable>();
        var references = CollectionTables.GetValue(collection) as List<LazyLoadReference<LocalizationTable>>;
        return references?.Select(reference => reference.asset).ToArray() ?? Array.Empty<LocalizationTable>();
    }

    static T[] FindAssets<T>() where T : Object => AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets" })
        .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal)
        .Select(AssetDatabase.LoadAssetAtPath<T>).Where(asset => asset != null).ToArray();

    sealed class RawEntry
    {
        public long Id;
        public string Key;
        public int Line;
    }

    static List<RawEntry> ReadRawEntries(Object asset)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new List<RawEntry>();
        string text = File.ReadAllText(path);
        if (!text.StartsWith("%YAML", StringComparison.Ordinal)) return new List<RawEntry>();
        var matches = SerializedId.Matches(text);
        var result = new List<RawEntry>(matches.Count);
        for (int index = 0; index < matches.Count; index++)
        {
            Match match = matches[index];
            if (!long.TryParse(match.Groups[1].Value, out long id)) continue;
            int end = index + 1 < matches.Count ? matches[index + 1].Index : text.Length;
            Match key = SerializedKey.Match(text, match.Index, end - match.Index);
            result.Add(new RawEntry
            {
                Id = id,
                Key = key.Success ? DecodeKey(key.Groups[1].Value.Trim()) : null,
                Line = 1 + text.Take(match.Index).Count(character => character == '\n')
            });
        }
        return result;
    }

    static void ValidateRawDuplicates(ProjectSLocalizationValidationReport report, Object asset, bool shared)
    {
        var entries = ReadRawEntries(asset);
        string path = AssetDatabase.GetAssetPath(asset);
        foreach (var group in entries.GroupBy(value => value.Id).Where(group => group.Count() > 1))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SERIALIZED_ID_DUPLICATE",
                $"Serialized {(shared ? "shared key" : "translation")} ID {group.Key} occurs more than once on disk.", path, line: group.Skip(1).First().Line);
        if (!shared) return;
        foreach (var group in entries.Where(value => value.Key != null).GroupBy(value => value.Key, StringComparer.Ordinal).Where(group => group.Count() > 1))
            report.Add(ProjectSLocalizationValidationSeverity.Error, "SERIALIZED_KEY_DUPLICATE",
                $"Serialized shared key '{group.Key}' occurs more than once on disk.", path, line: group.Skip(1).First().Line);
    }

    [Serializable] sealed class QuotedKey { public string value; }
    static string DecodeKey(string value)
    {
        if (value.StartsWith("\"", StringComparison.Ordinal))
        {
            try { return JsonUtility.FromJson<QuotedKey>("{\"value\":" + value + "}").value; }
            catch (ArgumentException) { return value; }
        }
        return value.Length >= 2 && value[0] == '\'' && value[value.Length - 1] == '\''
            ? value.Substring(1, value.Length - 2).Replace("''", "'") : value;
    }
}
