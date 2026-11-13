#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

public sealed class ProjectSLanguageCatalogTests
{
    string folder;
    ProjectSLanguageCatalog catalog;
    readonly Dictionary<string, string> localeGuids = new(StringComparer.Ordinal);

    [SetUp]
    public void SetUp()
    {
        folder = "Assets/__LanguageCatalogTests_" + Guid.NewGuid().ToString("N");
        AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
        catalog = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
    }

    [TearDown]
    public void TearDown()
    {
        if (catalog != null) Object.DestroyImmediate(catalog);
        AssetDatabase.DeleteAsset(folder);
        localeGuids.Clear();
    }

    [Test]
    public void CommittedCatalogLoadsFromResourcesAndHasValidReleasedLocaleReferences()
    {
        ProjectSLanguageCatalog actual = ProjectSLanguageCatalog.Load();
        Assert.That(actual, Is.Not.Null);
        Assert.That(actual.GetConfigurationErrors(), Is.Empty);
        Assert.That(actual.ResolveDisplayLanguage(null)?.Code, Is.EqualTo(actual.DefaultLanguageCode));
        foreach (ProjectSLanguageDefinition language in actual.Languages)
        {
            Assert.That(language.Locale, Is.Not.Null, language.Code);
            Assert.That(language.Locale.Identifier.Code, Is.EqualTo(language.Code));
            if (language.State == ProjectSLanguageState.Released)
                Assert.That(actual.GetReleasedCode(language.Code), Is.EqualTo(language.Code));
        }
        var serialized = new SerializedObject(actual);
        SerializedProperty entries = serialized.FindProperty("languages");
        Assert.That(entries.GetArrayElementAtIndex(0).FindPropertyRelative("localeAssetGuid").propertyType,
            Is.EqualTo(SerializedPropertyType.String), "Resources must not directly depend on Addressable Locale assets.");
    }

    [Test]
    public void ANewLanguageBecomesSelectableByChangingCatalogDataWithoutAnotherLanguageBranch()
    {
        Configure("en", ("en", true, "", Array.Empty<string>()), ("fr", false, "en", new[] { "fr-FR" }));
        Assert.That(catalog.GetConfigurationErrors(), Is.Empty);
        Assert.That(catalog.GetReleasedCode("fr"), Is.Null);
        Assert.That(catalog.ResolveDisplayLanguage("fr")?.Code, Is.EqualTo("en"));
        var serialized = new SerializedObject(catalog);
        serialized.FindProperty("languages").GetArrayElementAtIndex(1).FindPropertyRelative("state").enumValueIndex =
            (int)ProjectSLanguageState.Released;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        Assert.That(catalog.GetConfigurationErrors(), Is.Empty);
        Assert.That(catalog.GetReleasedCode(" FR-fr "), Is.EqualTo("fr"));
        Assert.That(catalog.ResolveDisplayLanguage("fr")?.Locale.Identifier.Code, Is.EqualTo("fr"));
    }

    [Test]
    public void ExplicitAliasesNeverCollapseDifferentChineseScriptsOrPortugueseRegions()
    {
        Configure("en", ("en", true, "", Array.Empty<string>()),
            ("zh-Hans", true, "en", new[] { "zh-CN" }),
            ("zh-Hant", true, "en", new[] { "zh-TW" }),
            ("pt-BR", true, "en", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors(), Is.Empty);
        Assert.That(catalog.GetReleasedCode("zh-cn"), Is.EqualTo("zh-Hans"));
        Assert.That(catalog.GetReleasedCode("ZH-TW"), Is.EqualTo("zh-Hant"));
        Assert.That(catalog.GetReleasedCode("pt-PT"), Is.Null);
        Assert.That(catalog.GetReleasedCode("zh"), Is.Null);
        Assert.That(catalog.ResolveDisplayLanguage("pt-PT")?.Code, Is.EqualTo("en"));
    }

    [Test]
    public void AliasConflictsAndDuplicateCodesAreRejected()
    {
        Configure("en", ("en", true, "", new[] { "fr" }), ("fr", true, "en", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("conflicts")), Is.True);
        Configure("en", ("en", true, "", Array.Empty<string>()), ("EN", true, "en", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("Duplicate")), Is.True);
    }

    [Test]
    public void FallbackCyclesUnknownTargetsAndDevelopmentDefaultsAreRejected()
    {
        Configure("en", ("en", true, "", Array.Empty<string>()),
            ("ko", true, "ja", Array.Empty<string>()), ("ja", true, "ko", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("cycle")), Is.True);
        Configure("en", ("en", true, "", Array.Empty<string>()), ("fr", true, "missing", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("unknown/noncanonical")), Is.True);
        Configure("fr", ("en", true, "", Array.Empty<string>()), ("fr", false, "en", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("default language")), Is.True);
    }

    [Test]
    public void AReleasedLanguageCannotFallBackToAnUnreleasedLanguage()
    {
        Configure("en", ("en", true, "", Array.Empty<string>()),
            ("ko", true, "fr", Array.Empty<string>()), ("fr", false, "en", Array.Empty<string>()));
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("cannot fall back to development")), Is.True);
    }

    [Test]
    public void MissingOrMismatchedLocaleAssetsAreConfigurationErrors()
    {
        Configure("en", ("en", true, "", Array.Empty<string>()), ("fr", true, "en", Array.Empty<string>()));
        var serialized = new SerializedObject(catalog);
        SerializedProperty locale = serialized.FindProperty("languages").GetArrayElementAtIndex(1).FindPropertyRelative("localeAssetGuid");
        locale.stringValue = "00000000000000000000000000000000";
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("requires a Unity Locale")), Is.True);
        locale.stringValue = localeGuids["en"];
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.That(catalog.GetConfigurationErrors().Any(value => value.Contains("does not match Locale")), Is.True);
    }

    [Test]
    public void AServerPreferenceFromANewerBuildSurvivesCacheProjectionAndOtherProfileChanges()
    {
        var local = new UserProfileData { languageCode = "ko" };
        var server = new RemotePlayerProfile { languageCode = "it", displayName = "Visitor" };
        RemoteUserProfileProjection.ApplyToLocalCache(local, new RemotePlayerState { profile = server });
        Assert.That(local.languageCode, Is.EqualTo("it"), "Unsupported is different from unset.");
        ProjectSLanguageCatalog actual = ProjectSLanguageCatalog.Load();
        Assert.That(actual.GetReleasedCode(local.languageCode), Is.Null);
        ProjectSLanguageDefinition displayed = actual.ResolveDisplayLanguage(local.languageCode);
        Assert.That(displayed, Is.Not.Null);
        Assert.That(displayed.Code, Is.EqualTo(actual.DefaultLanguageCode));
        Assert.That(local.languageCode, Is.EqualTo("it"), "Resolving a display fallback must not rewrite the saved preference.");
        local.userName = "Changed name";
        RemotePlayerProfile upload = RemoteUserProfileProjection.FromLocal(local, server);
        Assert.That(upload.languageCode, Is.EqualTo("it"));
        Assert.That(upload.displayName, Is.EqualTo("Changed name"));
        Assert.That(RemoteUserProfileProjection.IsEquivalent(
            new RemotePlayerProfile { languageCode = "fr" }, new RemotePlayerProfile { languageCode = "en" }), Is.False);
    }

    void Configure(string defaultCode, params (string code, bool released, string fallback, string[] aliases)[] definitions)
    {
        var serialized = new SerializedObject(catalog);
        serialized.FindProperty("defaultLanguageCode").stringValue = defaultCode;
        SerializedProperty entries = serialized.FindProperty("languages");
        entries.arraySize = definitions.Length;
        for (int index = 0; index < definitions.Length; index++)
        {
            var definition = definitions[index];
            if (!localeGuids.TryGetValue(definition.code, out string guid))
            {
                Locale locale = Locale.CreateLocale(definition.code);
                string path = folder + "/" + localeGuids.Count + "_" + definition.code + ".asset";
                // A primary Locale asset triggers the package's global locale/
                // Addressables registration hooks. Sub-assets keep fixtures isolated.
                var container = new TextAsset("Isolated language catalog fixture");
                AssetDatabase.CreateAsset(container, path);
                AssetDatabase.AddObjectToAsset(locale, container);
                EditorUtility.SetDirty(locale);
                AssetDatabase.SaveAssetIfDirty(locale);
                guid = AssetDatabase.AssetPathToGUID(path);
                localeGuids.Add(definition.code, guid);
            }
            SerializedProperty entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("code").stringValue = definition.code;
            entry.FindPropertyRelative("nativeName").stringValue = definition.code;
            entry.FindPropertyRelative("localeAssetGuid").stringValue = guid;
            entry.FindPropertyRelative("state").enumValueIndex = definition.released ? 1 : 0;
            entry.FindPropertyRelative("fallbackCode").stringValue = definition.fallback;
            SerializedProperty aliases = entry.FindPropertyRelative("aliases");
            aliases.arraySize = definition.aliases.Length;
            for (int i = 0; i < definition.aliases.Length; i++) aliases.GetArrayElementAtIndex(i).stringValue = definition.aliases[i];
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif
