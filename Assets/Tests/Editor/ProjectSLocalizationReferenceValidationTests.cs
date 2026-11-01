#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

public sealed class ProjectSLocalizationReferenceValidationTests
{
    const string FixtureGuid = "102030405060708090a0b0c0d0e0f001";
    const string NegativeId = "-9223372036854775807";
    string assetFolder, scratch;
    SharedTableData shared;
    StringTableCollection collection;
    ProjectSLocalizationValidationPolicy policy;

    [SetUp]
    public void SetUp()
    {
        string id = Guid.NewGuid().ToString("N");
        assetFolder = "Assets/__LocalizationReferenceFixture_" + id;
        AssetDatabase.CreateFolder("Assets", "__LocalizationReferenceFixture_" + id);
        scratch = Path.Combine(Path.GetTempPath(), "projects-localization-reference-" + id);
        Directory.CreateDirectory(scratch);
        shared = ScriptableObject.CreateInstance<SharedTableData>();
        shared.TableCollectionName = "Fixture";
        shared.AddKey("valid.key", -9223372036854775807L);
        AssetDatabase.CreateAsset(shared, assetFolder + "/Shared.asset");
        collection = ScriptableObject.CreateInstance<StringTableCollection>();
        typeof(LocalizationTableCollection).GetProperty("SharedData").SetValue(collection, shared);
        policy = ScriptableObject.CreateInstance<ProjectSLocalizationValidationPolicy>();
    }

    [TearDown]
    public void TearDown()
    {
        if (collection != null) UnityEngine.Object.DestroyImmediate(collection);
        if (policy != null) UnityEngine.Object.DestroyImmediate(policy);
        if (!string.IsNullOrEmpty(assetFolder)) AssetDatabase.DeleteAsset(assetFolder);
        if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
    }

    static string StringReference(string table, string key = "", string keyId = "0", string component = "-700000000000000001") =>
        "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1 &11\nGameObject:\n  m_Name: Fixture Label\n--- !u!114 &" + component +
        "\nMonoBehaviour:\n  m_GameObject: {fileID: 11}\n  m_EditorClassIdentifier: Unity.Localization::UnityEngine.Localization.Components.LocalizeStringEvent\n" +
        "  m_StringReference:\n    m_TableReference:\n      m_TableCollectionName: " + table +
        "\n    m_TableEntryReference:\n      m_KeyId: " + keyId + "\n      m_Key: " + key + "\n";

    ProjectSLocalizationValidationReport ValidateFixture(string yaml, ProjectSLocalizationValidationPolicy suppliedPolicy = null)
    {
        string path = Path.Combine(scratch, "Fixture.prefab");
        File.WriteAllText(path, yaml);
        string sceneBefore = EditorSceneManager.GetActiveScene().path;
        bool sceneDirty = EditorSceneManager.GetActiveScene().isDirty;
        var report = new ProjectSLocalizationValidationReport();
        ProjectSLocalizationReferenceValidator.ValidateText(report, path, FixtureGuid, File.ReadAllText(path), new[] { collection }, suppliedPolicy);
        Assert.That(File.ReadAllText(path), Is.EqualTo(yaml), "Validator must not repair the YAML.");
        Assert.That(EditorSceneManager.GetActiveScene().path, Is.EqualTo(sceneBefore));
        Assert.That(EditorSceneManager.GetActiveScene().isDirty, Is.EqualTo(sceneDirty));
        return report;
    }

    [Test]
    public void NumericReferencePreservesSigned64BitIdsAndReportsHierarchyAndLine()
    {
        var report = ValidateFixture(StringReference("GUID:" + shared.TableCollectionNameGuid.ToString("N"), "unused.key", NegativeId));
        Assert.That(report.referenceCount, Is.EqualTo(1));
        Assert.That(report.ErrorCount, Is.Zero);
        var reference = ProjectSLocalizationReferenceValidator.ReadReferences(StringReference("Fixture", keyId: NegativeId)).Single();
        Assert.That(reference.keyId, Is.EqualTo(NegativeId));
        Assert.That(reference.componentFileId, Is.EqualTo("-700000000000000001"));
        Assert.That(reference.objectPath, Does.Contain("Fixture Label").And.Contain("m_StringReference"));
        Assert.That(reference.line, Is.EqualTo(11));
    }

    [TestCase("Missing", "valid.key", "REFERENCE_TABLE_MISSING")]
    [TestCase("Fixture", "missing.key", "REFERENCE_KEY_MISSING")]
    [TestCase("Fixture", "", "REFERENCE_EMPTY")]
    [TestCase("", "", "REFERENCE_EMPTY")]
    public void InvalidReferencesAreErrorsAtTheFixtureObjectAndLine(string table, string key, string code)
    {
        var report = ValidateFixture(StringReference(table, key));
        var issue = report.issues.Single(issue => issue.severity == ProjectSLocalizationValidationSeverity.Error);
        Assert.That(issue.code, Is.EqualTo(code));
        Assert.That(issue.assetPath, Does.EndWith("Fixture.prefab"));
        Assert.That(issue.objectPath, Does.Contain("Fixture Label"));
        Assert.That(issue.line, Is.GreaterThan(0));
    }

    static string AppleAppInfoReference(string field, string table = "", string key = "",
        string type = "AppInfo", string metadataId = "123") =>
        "%YAML 1.1\n--- !u!114 &11400000\nMonoBehaviour:\n" +
        "  m_EditorClassIdentifier: Unity.Localization::UnityEngine.Localization.Settings.LocalizationSettings\n" +
        "  m_Metadata:\n    m_Items:\n    - rid: " + metadataId + "\n" +
        "  references:\n    version: 2\n    RefIds:\n    - rid: 123\n" +
        "      type: {class: " + type + ", ns: UnityEngine.Localization.Platform.iOS, asm: Unity.Localization}\n" +
        "      data:\n        " + field + ":\n          m_TableReference:\n            m_TableCollectionName: " + table +
        "\n          m_TableEntryReference:\n            m_KeyId: 0\n            m_Key: " + key + "\n";

    [TestCase("m_ShortName")]
    [TestCase("m_DisplayName")]
    [TestCase("m_CameraUsageDescription")]
    [TestCase("m_MicrophoneUsageDescription")]
    [TestCase("m_LocationUsageDescription")]
    [TestCase("m_UserTrackingUsageDescription")]
    public void RegisteredAppleAppInfoAllowsEmptyOptionalValuesButStillValidatesBindings(string field)
    {
        var blank = ValidateFixture(AppleAppInfoReference(field));
        Assert.That(blank.ErrorCount, Is.Zero);
        Assert.That(blank.issues.Single().code, Is.EqualTo("REFERENCE_OPTIONAL_APP_INFO"));
        Assert.That(ValidateFixture(AppleAppInfoReference(field, "Fixture", "valid.key")).ErrorCount, Is.Zero);
        Assert.That(ValidateFixture(AppleAppInfoReference(field, "Fixture")).issues.Single().code, Is.EqualTo("REFERENCE_EMPTY"));
        Assert.That(ValidateFixture(AppleAppInfoReference(field, key: "valid.key")).issues.Single().code, Is.EqualTo("REFERENCE_EMPTY"));
        Assert.That(ValidateFixture(AppleAppInfoReference(field, "Missing", "valid.key")).issues.Single().code, Is.EqualTo("REFERENCE_TABLE_MISSING"));
        Assert.That(ValidateFixture(AppleAppInfoReference(field, "Fixture", "missing.key")).issues.Single().code, Is.EqualTo("REFERENCE_KEY_MISSING"));
    }

    [Test]
    public void AppleMetadataRuleDoesNotExemptUiBindingsUnknownTypesFieldsOrUnregisteredMetadata()
    {
        foreach (string yaml in new[] { StringReference(""), AppleAppInfoReference("m_OtherField"),
            AppleAppInfoReference("m_DisplayName", type: "OtherInfo"),
            AppleAppInfoReference("m_DisplayName", metadataId: "999"),
            AppleAppInfoReference("m_DisplayName").Replace("UnityEngine.Localization.Settings.LocalizationSettings", "OtherSettings") })
            Assert.That(ValidateFixture(yaml).issues.Single().code, Is.EqualTo("REFERENCE_EMPTY"));
    }

    [Test]
    public void TraitSiblingPairsStayWithinTheirOwnSequenceItemsAndOptionalBlanksAreWarnings()
    {
        string yaml = "%YAML 1.1\n--- !u!114 &11400000\nMonoBehaviour:\n  m_Name: Skill Fixture\n  entries:\n" +
            "  - title:\n      tableKey: Fixture\n      key: valid.key\n      arguments: []\n" +
            "    description:\n      tableKey: \n      key: \n      arguments: []\n" +
            "  - title:\n      tableKey: Missing\n      key: valid.key\n      arguments: []\n";
        var report = ValidateFixture(yaml);
        Assert.That(report.referenceCount, Is.EqualTo(3));
        Assert.That(report.issues.Count(issue => issue.code == "REFERENCE_TABLE_MISSING"), Is.EqualTo(1));
        Assert.That(report.issues.Count(issue => issue.code == "REFERENCE_LEGACY_FALLBACK"), Is.EqualTo(1));
        Assert.That(report.issues.Single(issue => issue.code == "REFERENCE_TABLE_MISSING").objectPath, Does.Contain("entries[1].title"));
    }

    [Test]
    public void ExemptionRequiresTheExactAssetComponentPropertyAndOnlyPermitsEntirelyEmptyReferences()
    {
        var exemption = new ProjectSLocalizationValidationPolicy.DynamicReferenceExemption
        {
            assetGuid = FixtureGuid, componentFileId = "-700000000000000001", propertyPath = "m_StringReference",
            reason = "Fixture controller supplies the localized candidate at runtime."
        };
        policy.dynamicReferenceExemptions.Add(exemption);
        Assert.That(ValidateFixture(StringReference(""), policy).ErrorCount, Is.Zero);
        Assert.That(ValidateFixture(StringReference("Missing", "valid.key"), policy).ErrorCount, Is.EqualTo(1));
        Assert.That(ValidateFixture(StringReference("", component: "-700000000000000002"), policy).ErrorCount, Is.EqualTo(1));
        exemption.assetGuid = "ffffffffffffffffffffffffffffffff";
        Assert.That(ValidateFixture(StringReference(""), policy).ErrorCount, Is.EqualTo(1));
        exemption.assetGuid = FixtureGuid; exemption.propertyPath = "anotherReference";
        Assert.That(ValidateFixture(StringReference(""), policy).ErrorCount, Is.EqualTo(1));
    }

    [Test]
    public void UnusedExemptionIsReportedAndExclusionUsesFolderBoundaries()
    {
        policy.dynamicReferenceExemptions.Add(new ProjectSLocalizationValidationPolicy.DynamicReferenceExemption
        { assetGuid = FixtureGuid, componentFileId = "123", propertyPath = "m_StringReference", reason = "Owned by fixture." });
        policy.excludedPathPrefixes.Add("Assets/Vendor");
        var report = new ProjectSLocalizationValidationReport();
        ProjectSLocalizationReferenceValidator.ReportStaleExemptions(report, policy,
            new HashSet<ProjectSLocalizationValidationPolicy.DynamicReferenceExemption>());
        Assert.That(report.issues.Single().code, Is.EqualTo("REFERENCE_EXEMPTION_STALE"));
        Assert.That(policy.IsExcluded("Assets/Vendor/Scene.unity"), Is.True);
        Assert.That(policy.IsExcluded("Assets/VendorGame/Scene.unity"), Is.False);
        Assert.That(ProjectSLocalizationReferenceValidator.IsCandidate("Assets/Any/NewFeature.prefab"), Is.True);
        Assert.That(ProjectSLocalizationReferenceValidator.IsCandidate("Packages/Vendor/Scene.unity"), Is.False);
    }

    [Test]
    public void IncompleteSiblingStructureAndDuplicateDocumentIdsAreErrorsInsteadOfEscapingValidation()
    {
        var incomplete = ValidateFixture("%YAML 1.1\n--- !u!114 &1\nMonoBehaviour:\n  m_Name: Broken\n  title:\n    tableKey: Fixture\n");
        Assert.That(incomplete.issues.Single().code, Is.EqualTo("REFERENCE_STRUCTURE_INVALID"));
        var duplicate = ValidateFixture(StringReference("Fixture", "valid.key") + "--- !u!114 &11\nMonoBehaviour:\n  m_Name: Duplicate\n");
        Assert.That(duplicate.issues.Single().code, Is.EqualTo("REFERENCE_PARSE_FAILED"));
    }

    [Test]
    public void QuotedWrappedAndUnicodeScalarsAreDecodedWithoutChangingTheAsset()
    {
        shared.AddKey("very long key", 100);
        string yaml = "%YAML 1.1\n--- !u!114 &1\nMonoBehaviour:\n  m_Name: \"\\uD14C\\uC2A4\\uD2B8\"\n  title:\n    tableKey: Fixture\n    key: \"very long\n      key\"\n";
        var report = ValidateFixture(yaml);
        Assert.That(report.ErrorCount, Is.Zero);
        Assert.That(ProjectSLocalizationReferenceValidator.ReadReferences(yaml).Single().objectPath, Does.Contain("테스트"));
    }

    [TestCase("{{literal}} {0,-8:N2} {2} {0}", false, "0,2")]
    [TestCase("{user.name} {0:plural:one|many}", true, "0,user")]
    [TestCase("{0:plural:{1} item|{1} items}", true, "0,1")]
    public void RealFormatParsersAcceptEscapingAndExtractRequiredArguments(string value, bool smart, string expected)
    {
        Assert.That(ProjectSLocalizationFormatValidator.TryGetArgumentContract(value, smart, out var arguments, out string error), Is.True, error);
        Assert.That(string.Join(",", arguments.OrderBy(argument => argument, StringComparer.Ordinal)), Is.EqualTo(expected));
    }

    [TestCase("{0", false)]
    [TestCase("{player}", false)]
    [TestCase("Value }", false)]
    [TestCase("{0,}", false)]
    [TestCase("{user", true)]
    [TestCase("{0:plural:{1}|{2}", true)]
    public void MalformedCompositeAndSmartFormatsFail(string value, bool smart)
    {
        Assert.That(ProjectSLocalizationFormatValidator.TryGetArgumentContract(value, smart, out _, out string error), Is.False);
        Assert.That(error, Is.Not.Empty);
    }

    [Test]
    public void PerKeyContractsAllowReorderingButRejectMissingArgumentsAndBrokenRichText()
    {
        StringTable english = CreateTable("en", "<color=red>{0}</color> {1}");
        StringTable korean = CreateTable("ko", "{1} <color=red>{0}</color>");
        SetTables(english, korean);
        var report = new ProjectSLocalizationValidationReport();
        ProjectSLocalizationFormatValidator.Validate(report, new[] { collection });
        Assert.That(report.ErrorCount, Is.Zero);
        korean.GetEntry(-9223372036854775807L).Value = "<color=red>{0}";
        report = new ProjectSLocalizationValidationReport();
        ProjectSLocalizationFormatValidator.Validate(report, new[] { collection });
        Assert.That(report.issues.Any(issue => issue.code == "FORMAT_ARGUMENT_MISMATCH"), Is.True);
        Assert.That(report.issues.Any(issue => issue.code == "FORMAT_RICH_TEXT_UNBALANCED"), Is.True);
    }

    [Test]
    public void FormatUsesTheCatalogDefaultAndDevelopmentDefectsRemainWarnings()
    {
        var catalog = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        try
        {
            typeof(ProjectSLanguageCatalog).GetField("defaultLanguageCode", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(catalog, "ko");
            var definitions = new List<ProjectSLanguageDefinition>();
            foreach (string code in new[] { "en", "ko", "fr" })
            {
                var definition = new ProjectSLanguageDefinition();
                typeof(ProjectSLanguageDefinition).GetField("code", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(definition, code);
                typeof(ProjectSLanguageDefinition).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(definition,
                    code == "fr" ? ProjectSLanguageState.Development : ProjectSLanguageState.Released);
                definitions.Add(definition);
            }
            typeof(ProjectSLanguageCatalog).GetField("languages", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(catalog, definitions);
            SetTables(CreateTable("en", "{0}"), CreateTable("ko", "{0} {1}"), CreateTable("fr", "<b>{0}"));
            var report = new ProjectSLocalizationValidationReport();
            ProjectSLocalizationFormatValidator.Validate(report, new[] { collection }, catalog);
            Assert.That(report.issues.Single(issue => issue.code == "FORMAT_ARGUMENT_MISMATCH" && issue.objectPath.EndsWith("[en]")).message,
                Does.Contain("'ko'"));
            Assert.That(report.issues.Where(issue => issue.objectPath.EndsWith("[fr]")).All(issue => issue.severity == ProjectSLocalizationValidationSeverity.Warning), Is.True);
            Assert.That(report.ErrorCount, Is.EqualTo(1));
        }
        finally { UnityEngine.Object.DestroyImmediate(catalog); }
    }

    [Test]
    public void RichTextBalanceHandlesSelfContainedCommandsAndNoParseRegions()
    {
        Assert.That(ProjectSLocalizationFormatValidator.GetRichTextErrors("<b><color=#fff>yes</color></b><sprite=0><br><noparse><b>literal</noparse>"), Is.Empty);
        Assert.That(ProjectSLocalizationFormatValidator.GetRichTextErrors("<b><i>wrong</b></i>"), Is.Not.Empty);
    }

    StringTable CreateTable(string locale, string value)
    {
        var table = ScriptableObject.CreateInstance<StringTable>();
        table.SharedData = shared;
        table.LocaleIdentifier = new LocaleIdentifier(locale);
        table.AddEntry(-9223372036854775807L, value);
        AssetDatabase.CreateAsset(table, assetFolder + "/" + locale + ".asset");
        return table;
    }

    void SetTables(params StringTable[] tables)
    {
        var values = tables.Select(table => new LazyLoadReference<LocalizationTable>(table)).ToList();
        typeof(LocalizationTableCollection).GetField("m_Tables", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(collection, values);
    }
}
#endif
