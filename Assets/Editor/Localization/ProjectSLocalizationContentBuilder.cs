using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;

/// <summary>Explicitly exports derived bootstrap/deployment data; build validation never repairs it.</summary>
public static class ProjectSLocalizationContentBuilder
{
    public const string SnapshotPath = "Assets/Resources/Localization/ProjectSLocalizationFallbacks.json";
    public const string ContractPath = "Infrastructure/boss-season-domain/python/project_s_languages.json";
    public const string DefaultsPath = "Infrastructure/boss-season-domain/python/project_s_localized_defaults.json";
    static readonly string[] BootstrapTables = { "ButtomUI", "RuntimeUI", "Tutorial" };

    public static ProjectSLocalization.Snapshot CreateSnapshot(ProjectSLanguageCatalog catalog)
    {
        if (catalog == null) throw new InvalidOperationException("The language catalog is missing.");
        var errors = catalog.GetConfigurationErrors().ToArray();
        if (errors.Length > 0) throw new InvalidOperationException(string.Join("\n", errors));
        var released = catalog.Languages.Where(l => l.State == ProjectSLanguageState.Released)
            .OrderBy(l => l.Code, StringComparer.Ordinal).ToArray();
        var entries = new List<ProjectSLocalization.Entry>();
        foreach (string name in BootstrapTables)
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(name)
                ?? throw new InvalidOperationException("Missing bootstrap String Table Collection: " + name);
            var tables = ProjectSLocalizationValidator.GetTablesWithoutRepair(collection);
            foreach (var key in collection.SharedData.Entries.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                var values = new List<ProjectSLocalization.Value>();
                foreach (var language in released)
                {
                    var table = tables.SingleOrDefault(t => t != null && t.LocaleIdentifier.Code == language.Code);
                    var value = table?.GetEntry(key.Id);
                    if (string.IsNullOrWhiteSpace(value?.LocalizedValue))
                        throw new InvalidOperationException(name + "/" + key.Key + ": missing " + language.Code + " copy.");
                    values.Add(new ProjectSLocalization.Value {
                        locale = language.Code, text = value.LocalizedValue, smart = value.IsSmart
                    });
                }
                entries.Add(new ProjectSLocalization.Entry { table = name, key = key.Key, values = values.ToArray() });
            }
        }
        return new ProjectSLocalization.Snapshot { entries = entries.ToArray() };
    }

    public static string CreateDefaultsJson(ProjectSLocalization.Snapshot snapshot)
    {
        return JsonUtility.ToJson(new ProjectSLocalization.Snapshot {
            entries = snapshot.entries.Where(e => e.table == ProjectSLocalization.RuntimeTable
                && e.key.StartsWith("mail.default_", StringComparison.Ordinal)).ToArray()
        }, true) + "\n";
    }

    [MenuItem("Tools/ProjectS/Localization/Generate Bootstrap and Deployment Data")]
    public static void Generate()
    {
        var catalog = ProjectSLanguageCatalog.Load();
        var snapshot = CreateSnapshot(catalog);
        ProjectSLocalizationBuildProcessor.WriteJson(SnapshotPath, JsonUtility.ToJson(snapshot, true) + "\n");
        ProjectSLocalizationBuildProcessor.WriteJson(ContractPath, ProjectSLanguageContractExporter.CreateJson(catalog));
        ProjectSLocalizationBuildProcessor.WriteJson(DefaultsPath, CreateDefaultsJson(snapshot));
        AssetDatabase.ImportAsset(SnapshotPath, ImportAssetOptions.ForceSynchronousImport);
        ProjectSLocalization.ReloadLocalSnapshot();
        Debug.Log("[Localization] Generated bootstrap copy and the server/admin language contract from the catalog and String Tables.");
    }

    public static IEnumerable<string> GetGeneratedDataErrors(ProjectSLanguageCatalog catalog)
    {
        ProjectSLocalization.Snapshot expected;
        try { expected = CreateSnapshot(catalog); }
        catch (Exception e) { return new[] { e.Message }; }
        var errors = new List<string>();
        var runtimeKeys = new HashSet<string>(expected.entries.Where(e => e.table == ProjectSLocalization.RuntimeTable).Select(e => e.key));
        var literal = new Regex("ProjectSLocalization\\.(?:Runtime|RuntimeForLocale)\\s*\\(\\s*\"(?<key>[A-Za-z0-9_.-]+)\"");
        foreach (string path in Directory.EnumerateFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories))
            foreach (Match match in literal.Matches(File.ReadAllText(path)))
                if (!runtimeKeys.Contains(match.Groups["key"].Value))
                    errors.Add(path + ": missing explicit runtime copy key " + match.Groups["key"].Value);
        CheckSnapshot(SnapshotPath, expected, errors);
        CheckSnapshot(DefaultsPath, JsonUtility.FromJson<ProjectSLocalization.Snapshot>(CreateDefaultsJson(expected)), errors);
        try
        {
            // Parse as the same schema before comparing, so insignificant JSON whitespace is allowed.
            if (!File.Exists(ContractPath) || !ProjectSLanguageContractExporter.MatchesJson(catalog, File.ReadAllText(ContractPath)))
                errors.Add("Deployment language contract is stale: " + ContractPath);
        }
        catch (Exception e) { errors.Add("Invalid deployment language contract: " + e.Message); }
        return errors;
    }

    static void CheckSnapshot(string path, ProjectSLocalization.Snapshot expected, List<string> errors)
    {
        try
        {
            var actual = File.Exists(path) ? JsonUtility.FromJson<ProjectSLocalization.Snapshot>(File.ReadAllText(path)) : null;
            if (actual == null || JsonUtility.ToJson(actual) != JsonUtility.ToJson(expected))
                errors.Add("Generated localized data is stale. Run Generate Bootstrap and Deployment Data: " + path);
        }
        catch (Exception e) { errors.Add(path + ": " + e.Message); }
    }
}
