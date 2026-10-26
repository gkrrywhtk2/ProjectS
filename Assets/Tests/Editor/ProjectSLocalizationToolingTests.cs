#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Localization;
using Object = UnityEngine.Object;

public sealed class ProjectSLocalizationToolingTests
{
    readonly List<ProjectSLanguageCatalog> catalogs = new();

    [TearDown]
    public void TearDown()
    {
        foreach (ProjectSLanguageCatalog catalog in catalogs) Object.DestroyImmediate(catalog);
        catalogs.Clear();
    }

    [TestCase(ProjectSLocalizationValidationSeverity.Info)]
    [TestCase(ProjectSLocalizationValidationSeverity.Warning)]
    public void BuildGateAllowsNonBlockingDiagnostics(ProjectSLocalizationValidationSeverity severity)
    {
        var report = new ProjectSLocalizationValidationReport();
        report.issues.Add(new ProjectSLocalizationValidationIssue { severity = severity, code = "TEST", message = "Review candidate locale." });
        Assert.DoesNotThrow(() => ProjectSLocalizationBuildProcessor.ThrowIfErrors(report));
    }

    [Test]
    public void BuildGateRejectsAnErrorAndIncludesItsActionableLocation()
    {
        var report = new ProjectSLocalizationValidationReport();
        report.issues.Add(new ProjectSLocalizationValidationIssue
        {
            severity = ProjectSLocalizationValidationSeverity.Error, code = "MISSING_TRANSLATION",
            message = "A released language is missing a translation.", assetPath = "Assets/Example.asset", line = 12
        });
        BuildFailedException failure = Assert.Throws<BuildFailedException>(() =>
            ProjectSLocalizationBuildProcessor.ThrowIfErrors(report));
        Assert.That(failure.Message, Does.Contain("MISSING_TRANSLATION"));
        Assert.That(failure.Message, Does.Contain("Assets/Example.asset:12"));
    }

    [Test]
    public void ReportJsonKeepsReadableSeveritiesCountsAndDeterministicOrdering()
    {
        var report = new ProjectSLocalizationValidationReport { localeCount = 3, collectionCount = 25, keyCount = 680 };
        var warning = new ProjectSLocalizationValidationIssue
            { severity = ProjectSLocalizationValidationSeverity.Warning, code = "CANDIDATE", message = "Not released." };
        var error = new ProjectSLocalizationValidationIssue
            { severity = ProjectSLocalizationValidationSeverity.Error, code = "MISSING", message = "Missing key.", assetPath = "Assets/Table.asset", line = 9 };
        report.issues.Add(warning);
        report.issues.Add(error);
        string first = ProjectSLocalizationBuildProcessor.CreateReportJson(report);
        report.issues.Reverse();

        Assert.That(ProjectSLocalizationBuildProcessor.CreateReportJson(report), Is.EqualTo(first));
        var snapshot = JsonUtility.FromJson<ReportSnapshot>(first);
        Assert.That(snapshot.errorCount, Is.EqualTo(1));
        Assert.That(snapshot.warningCount, Is.EqualTo(1));
        Assert.That(snapshot.keyCount, Is.EqualTo(680));
        Assert.That(snapshot.issues[0].severity, Is.EqualTo("Error"));
        Assert.That(snapshot.issues[0].assetPath, Is.EqualTo("Assets/Table.asset"));
    }

    [Test]
    public void CiReportPathRequiresOneExplicitJsonDestination()
    {
        string defaultPath = ProjectSLocalizationBuildProcessor.ResolveReportPath(new[] { "Unity" });
        Assert.That(defaultPath.Replace('\\', '/'), Does.EndWith("/Logs/LocalizationValidationReport.json"),
            "The default report must survive Unity's deletion of Temp on batch shutdown.");
        string path = ProjectSLocalizationBuildProcessor.ResolveReportPath(new[] { "Unity", "-localizationReport", "Temp/Localization/custom.json" });
        Assert.That(path.Replace('\\', '/'), Does.EndWith("/Temp/Localization/custom.json"));
        Assert.Throws<ArgumentException>(() => ProjectSLocalizationBuildProcessor.ResolveReportPath(new[] { "-localizationReport" }));
        Assert.Throws<ArgumentException>(() => ProjectSLocalizationBuildProcessor.ResolveReportPath(new[] { "-localizationReport", "Assets/Table.asset" }));
        Assert.Throws<ArgumentException>(() => ProjectSLocalizationBuildProcessor.ResolveReportPath(new[]
            { "-localizationReport", "one.json", "-localizationReport", "two.json" }));
    }

    [Test]
    public void LanguageContractIsStableAndSeparatesCandidatesFromReleasedLanguageCodes()
    {
        ProjectSLanguageCatalog first = CreateCatalog(false);
        ProjectSLanguageCatalog second = CreateCatalog(true);
        string json = ProjectSLanguageContractExporter.CreateJson(first);
        Assert.That(ProjectSLanguageContractExporter.CreateJson(second), Is.EqualTo(json));
        ContractSnapshot snapshot = JsonUtility.FromJson<ContractSnapshot>(json);
        Assert.That(snapshot.schemaVersion, Is.EqualTo(1));
        Assert.That(snapshot.defaultLanguageCode, Is.EqualTo("en"));
        Assert.That(snapshot.releasedLanguageCodes, Is.EqualTo(new[] { "en" }));
        Assert.That(snapshot.developmentLanguageCodes, Is.EqualTo(new[] { "ja" }));
        Assert.That(snapshot.languages[1].state, Is.EqualTo("development"));
        Assert.That(snapshot.languages[1].fallbackCode, Is.EqualTo("en"));
        Assert.That(snapshot.languages[1].aliases, Is.EqualTo(new[] { "ja-JP", "jpn" }));
    }

    [Test]
    public void LanguageContractRejectsInvalidCatalogInsteadOfExportingAnEmptyAllowlist()
    {
        ProjectSLanguageCatalog catalog = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        catalogs.Add(catalog);
        Assert.Throws<InvalidOperationException>(() => ProjectSLanguageContractExporter.CreateJson(catalog));
    }

    ProjectSLanguageCatalog CreateCatalog(bool reverse)
    {
        ProjectSLanguageCatalog catalog = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        catalogs.Add(catalog);
        ProjectSLanguageDefinition english = Language("en", "English", ProjectSLanguageState.Released, "");
        ProjectSLanguageDefinition japanese = Language("ja", "日本語", ProjectSLanguageState.Development, "en");
        Set(japanese, "aliases", reverse ? new List<string> { "jpn", "ja-JP" } : new List<string> { "ja-JP", "jpn" });
        Set(catalog, "defaultLanguageCode", "en");
        Set(catalog, "languages", reverse ? new List<ProjectSLanguageDefinition> { japanese, english }
            : new List<ProjectSLanguageDefinition> { english, japanese });
        return catalog;
    }

    static ProjectSLanguageDefinition Language(string code, string nativeName, ProjectSLanguageState state, string fallback)
    {
        string assetName = code == "ja" ? "Japanese (ja)" : "English (en)";
        string path = "Assets/_Locale/" + assetName + ".asset";
        Assert.That(AssetDatabase.LoadAssetAtPath<Locale>(path), Is.Not.Null);
        var language = new ProjectSLanguageDefinition();
        Set(language, "code", code); Set(language, "nativeName", nativeName);
        Set(language, "localeAssetGuid", AssetDatabase.AssetPathToGUID(path));
        Set(language, "state", state); Set(language, "fallbackCode", fallback);
        return language;
    }

    static void Set(object target, string name, object value) => target.GetType()
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    [Serializable] sealed class ReportSnapshot
    {
        public int errorCount, warningCount, keyCount;
        public IssueSnapshot[] issues;
    }
    [Serializable] sealed class IssueSnapshot { public string severity, assetPath; }
    [Serializable] sealed class ContractSnapshot
    {
        public int schemaVersion;
        public string defaultLanguageCode;
        public string[] releasedLanguageCodes, developmentLanguageCodes;
        public ContractLanguage[] languages;
    }
    [Serializable] sealed class ContractLanguage { public string state, fallbackCode; public string[] aliases; }
}
#endif
