#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using Object = UnityEngine.Object;

public sealed class ProjectSLocalizationTableValidationTests
{
    string folder;
    ProjectSLanguageCatalog catalog;
    StringTableCollection collection;
    SharedTableData shared;
    StringTable english;
    StringTable french;
    Locale englishLocale;
    Locale frenchLocale;
    AddressableAssetSettings settings;
    AddressableAssetGroup group;
    long keyId;
    readonly List<Object> transientObjects = new();
    readonly List<StringTable> tables = new();
    readonly List<SharedTableData> sharedAssets = new();

    [SetUp]
    public void SetUp()
    {
        folder = "Assets/__ProjectSLocalizationValidation_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
        // Locale/Collection main assets trigger Localization's import processor,
        // which registers them in the project's real settings. Persist fixtures
        // as TextAsset sub-assets instead, retaining genuine GUIDs and file data.
        englishLocale = Persist(Locale.CreateLocale("en"), "English");
        frenchLocale = Persist(Locale.CreateLocale("fr"), "French");
        shared = Persist(ScriptableObject.CreateInstance<SharedTableData>(), "Shared");
        shared.TableCollectionName = "Validation Fixture";
        SetField(shared, "m_TableCollectionNameGuid", Guid.Parse(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shared))));
        keyId = shared.AddKey("greeting").Id;
        sharedAssets.Add(shared);
        english = CreateTable("en", "Hello", "EnglishTable");
        french = CreateTable("fr", "Bonjour", "FrenchTable");
        collection = Persist(ScriptableObject.CreateInstance<StringTableCollection>(), "Collection");
        SetField(collection, "m_SharedTableData", new LazyLoadReference<SharedTableData> { asset = shared });
        SetCollectionTables(english, french);
        catalog = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        transientObjects.Add(catalog);
        ConfigureCatalog(ProjectSLanguageState.Released);

        settings = AddressableAssetSettings.Create(folder + "/Unused", "Fixture Settings", false, false);
        transientObjects.Add(settings);
        group = settings.CreateGroup("Fixture Group", true, false, false, null, typeof(BundledAssetGroupSchema));
        transientObjects.Add(group);
        foreach (var schema in group.Schemas) transientObjects.Add(schema);
        Register(englishLocale, englishLocale.LocaleName, "Locale");
        Register(frenchLocale, frenchLocale.LocaleName, "Locale");
        Register(shared, AssetDatabase.GetAssetPath(shared));
        Register(english, shared.TableCollectionName + "_en", "Locale-en");
        Register(french, shared.TableCollectionName + "_fr", "Locale-fr");
        SaveFixture(shared);
        SaveFixture(english);
        SaveFixture(french);
        SaveFixture(collection);
    }

    [TearDown]
    public void TearDown()
    {
        // The main asset is TextAsset, so deleting only this owned folder also
        // avoids Localization's global RemoveLocale/RemoveCollection hooks.
        if (!string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
        for (int index = transientObjects.Count - 1; index >= 0; index--)
            if (transientObjects[index] != null) Object.DestroyImmediate(transientObjects[index]);
        transientObjects.Clear();
        tables.Clear();
        sharedAssets.Clear();
    }

    [Test]
    public void CompleteCatalogMatchesEveryCollectionTableKeyAndAddressableWithoutErrors()
    {
        var report = Validate();

        Assert.That(report.HasErrors, Is.False, Describe(report));
        Assert.That(report.WarningCount, Is.Zero, Describe(report));
        Assert.That(report.localeCount, Is.EqualTo(2));
        Assert.That(report.collectionCount, Is.EqualTo(1));
        Assert.That(report.tableCount, Is.EqualTo(2));
        Assert.That(report.keyCount, Is.EqualTo(1));
        Assert.That(report.translationCount, Is.EqualTo(2));
    }

    [TestCase(ProjectSLanguageState.Released, ProjectSLocalizationValidationSeverity.Error)]
    [TestCase(ProjectSLanguageState.Development, ProjectSLocalizationValidationSeverity.Warning)]
    public void MissingLocaleTableUsesTheCatalogReleaseState(ProjectSLanguageState state,
        ProjectSLocalizationValidationSeverity expectedSeverity)
    {
        ConfigureCatalog(state);
        SetCollectionTables(english);
        tables.Remove(french);

        AssertIssue(Validate(), "TABLE_LOCALE_MISSING", expectedSeverity);
    }

    [TestCase(ProjectSLanguageState.Released, ProjectSLocalizationValidationSeverity.Error)]
    [TestCase(ProjectSLanguageState.Development, ProjectSLocalizationValidationSeverity.Warning)]
    public void MissingTranslationIsNotMaskedByConfiguredEnglishFallback(ProjectSLanguageState state,
        ProjectSLocalizationValidationSeverity expectedSeverity)
    {
        ConfigureCatalog(state);
        french.Remove(keyId);

        AssertIssue(Validate(), "TRANSLATION_MISSING", expectedSeverity);
    }

    [Test]
    public void WhitespaceTranslationIsAReleaseError()
    {
        french.AddEntry(keyId, " \t\n ");

        AssertIssue(Validate(), "TRANSLATION_EMPTY");
    }

    [Test]
    public void DuplicateSharedIdsAndKeysAreDetectedBeforeDictionaryLookupCanHideThem()
    {
        var duplicate = shared.AddKey("other");
        SetField(duplicate, "m_Id", keyId);
        SetField(duplicate, "m_Key", "greeting");

        var report = Validate();

        AssertIssue(report, "SHARED_ID_DUPLICATE");
        AssertIssue(report, "SHARED_KEY_DUPLICATE");
    }

    [Test]
    public void DuplicateSerializedTranslationIdIsDetectedEvenWhenLoadedDictionaryIsValid()
    {
        string path = AssetDatabase.GetAssetPath(french);
        string original = File.ReadAllText(path);
        string marker = "  m_TableData:\n";
        Assert.That(original.Contains(marker), Is.True, "Fixture must use Unity text serialization.");
        File.WriteAllText(path, original.Replace(marker, marker +
            $"  - m_Id: {keyId}\n    m_Localized: Duplicate\n    m_Metadata:\n      m_Items: []\n"));
        try
        {
            Assert.That(french.Values.Count, Is.EqualTo(1));
            var issue = Validate().issues.Single(value => value.code == "SERIALIZED_ID_DUPLICATE");
            Assert.That(issue.assetPath, Is.EqualTo(path));
            Assert.That(issue.line, Is.GreaterThan(0));
        }
        finally { File.WriteAllText(path, original); }
    }

    [Test]
    public void DuplicateSerializedQuotedKeyIsDetectedWithoutReimportingOrRepairingTheAsset()
    {
        string path = AssetDatabase.GetAssetPath(shared);
        string original = File.ReadAllText(path);
        string marker = "  m_Entries:\n";
        File.WriteAllText(path, original.Replace(marker, marker +
            $"  - m_Id: {keyId + 1}\n    m_Key: \"greeting\"\n    m_Metadata:\n      m_Items: []\n"));
        try { AssertIssue(Validate(), "SERIALIZED_KEY_DUPLICATE"); }
        finally { File.WriteAllText(path, original); }
    }

    [Test]
    public void OrphanEntriesAndTableSharedDataMismatchesAreErrors()
    {
        french.AddEntry(keyId + 1, "Unowned entry");
        var foreignShared = Persist(ScriptableObject.CreateInstance<SharedTableData>(), "ForeignShared");
        french.SharedData = foreignShared;

        var report = Validate();

        AssertIssue(report, "TABLE_ENTRY_ORPHAN");
        AssertIssue(report, "TABLE_SHARED_DATA_MISMATCH");
    }

    [Test]
    public void LooseTablesAndSharedDataAreReportedRatherThanAutomaticallyAttached()
    {
        SetCollectionTables(english);
        var looseShared = Persist(ScriptableObject.CreateInstance<SharedTableData>(), "LooseShared");
        sharedAssets.Add(looseShared);

        var report = Validate();

        AssertIssue(report, "TABLE_ORPHAN");
        AssertIssue(report, "SHARED_DATA_ORPHAN");
    }

    [Test]
    public void LocaleRegistrationIsRequiredEvenWhenATableHasTranslations()
    {
        settings.RemoveAssetEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(frenchLocale)), false);

        AssertIssue(Validate(), "ADDRESSABLE_ASSET_MISSING");
    }

    [Test]
    public void TableAddressAndLocaleLabelMustMatchRuntimeLookupKeys()
    {
        var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(french)));
        entry.address = "Wrong address";
        entry.SetLabel("Locale-fr", false, false, false);
        entry.SetLabel("Locale-ja", true, true, false);

        var report = Validate();

        AssertIssue(report, "ADDRESSABLE_ADDRESS_INVALID");
        AssertIssue(report, "ADDRESSABLE_LABEL_MISSING");
        AssertIssue(report, "ADDRESSABLE_LOCALE_LABEL_INVALID");
    }

    [Test]
    public void ExcludedAddressableGroupsAndDisabledCatalogLookupsAreErrors()
    {
        var bundle = group.GetSchema<BundledAssetGroupSchema>();
        bundle.IncludeInBuild = false;
        AssertIssue(Validate(), "ADDRESSABLE_GROUP_EXCLUDED");
        bundle.IncludeInBuild = true;
        bundle.IncludeLabelsInCatalog = false;
        AssertIssue(Validate(), "ADDRESSABLE_CATALOG_LOOKUP_DISABLED");
    }

    [Test]
    public void AReleasedFallbackCycleIsACatalogError()
    {
        var serialized = new SerializedObject(catalog);
        serialized.FindProperty("languages").GetArrayElementAtIndex(1)
            .FindPropertyRelative("fallbackCode").stringValue = "fr";
        serialized.ApplyModifiedPropertiesWithoutUndo();

        AssertIssue(Validate(), "CATALOG_INVALID");
    }

    [Test]
    public void ValidationDoesNotRemoveBrokenReferencesOrDirtyTheCollection()
    {
        var references = GetTableReferences();
        references.Add(default);
        bool wasDirty = EditorUtility.IsDirty(collection);

        var report = Validate();

        AssertIssue(report, "COLLECTION_TABLE_REFERENCE_MISSING");
        Assert.That(GetTableReferences().Count, Is.EqualTo(3));
        Assert.That(ProjectSLocalizationValidator.GetTablesWithoutRepair(collection).Count, Is.EqualTo(3));
        Assert.That(EditorUtility.IsDirty(collection), Is.EqualTo(wasDirty));
    }

    ProjectSLocalizationValidationReport Validate() => ProjectSLocalizationValidator.ValidateSnapshot(
        catalog, new[] { collection }, settings, tables, sharedAssets);

    void ConfigureCatalog(ProjectSLanguageState frenchState)
    {
        var serialized = new SerializedObject(catalog);
        serialized.FindProperty("defaultLanguageCode").stringValue = "en";
        var languages = serialized.FindProperty("languages");
        languages.arraySize = 2;
        ConfigureLanguage(languages.GetArrayElementAtIndex(0), "en", englishLocale, ProjectSLanguageState.Released, "");
        ConfigureLanguage(languages.GetArrayElementAtIndex(1), "fr", frenchLocale, frenchState, "en");
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ConfigureLanguage(SerializedProperty language, string code, Locale locale,
        ProjectSLanguageState state, string fallback)
    {
        language.FindPropertyRelative("code").stringValue = code;
        language.FindPropertyRelative("nativeName").stringValue = code;
        language.FindPropertyRelative("localeAssetGuid").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(locale));
        language.FindPropertyRelative("state").enumValueIndex = (int)state;
        language.FindPropertyRelative("fallbackCode").stringValue = fallback;
        language.FindPropertyRelative("aliases").arraySize = 0;
    }

    T Persist<T>(T asset, string name) where T : Object
    {
        string path = folder + "/" + name + ".asset";
        AssetDatabase.CreateAsset(new TextAsset("Localization validator fixture"), path);
        asset.name = name;
        AssetDatabase.AddObjectToAsset(asset, path);
        SaveFixture(asset);
        return asset;
    }

    StringTable CreateTable(string code, string value, string name)
    {
        var table = ScriptableObject.CreateInstance<StringTable>();
        table.SharedData = shared;
        table.LocaleIdentifier = new LocaleIdentifier(code);
        table.AddEntry(keyId, value);
        Persist(table, name);
        tables.Add(table);
        return table;
    }

    AddressableAssetEntry Register(Object asset, string address, string label = null)
    {
        var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)), group, false, false);
        entry.address = address;
        if (label != null) entry.SetLabel(label, true, true, false);
        return entry;
    }

    void SetCollectionTables(params StringTable[] values) => SetField(collection, "m_Tables",
        values.Select(table => new LazyLoadReference<LocalizationTable> { asset = table }).ToList());

    List<LazyLoadReference<LocalizationTable>> GetTableReferences() =>
        (List<LazyLoadReference<LocalizationTable>>)FindField(collection.GetType(), "m_Tables").GetValue(collection);

    static void SetField(object target, string name, object value) => FindField(target.GetType(), name).SetValue(target, value);

    static FieldInfo FindField(Type type, string name)
    {
        for (; type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null) return field;
        }
        throw new MissingFieldException(name);
    }

    static void SaveFixture(Object asset)
    {
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
    }

    static string Describe(ProjectSLocalizationValidationReport report) =>
        string.Join("\n", report.issues.Select(issue => issue.code + ": " + issue.message));

    static void AssertIssue(ProjectSLocalizationValidationReport report, string code,
        ProjectSLocalizationValidationSeverity severity = ProjectSLocalizationValidationSeverity.Error) =>
        Assert.That(report.issues.Any(issue => issue.code == code && issue.severity == severity), Is.True, Describe(report));
}
#endif
