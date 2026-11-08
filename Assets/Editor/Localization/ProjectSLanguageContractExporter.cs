using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Exports the Unity catalog as a stable contract for future server/tool consumers.</summary>
public static class ProjectSLanguageContractExporter
{
    [MenuItem("Tools/ProjectS/Localization/Export Language Contract")]
    public static void ExportFromMenu()
    {
        ProjectSLanguageCatalog catalog = ProjectSLanguageCatalog.Load();
        if (catalog == null)
        {
            EditorUtility.DisplayDialog("Language Contract", "The ProjectS language catalog is missing.", "OK");
            return;
        }
        string json;
        try { json = CreateJson(catalog); }
        catch (InvalidOperationException exception)
        {
            EditorUtility.DisplayDialog("Language Contract", exception.Message, "OK");
            return;
        }
        string path = EditorUtility.SaveFilePanel("Export ProjectS Language Contract",
            Path.GetDirectoryName(Application.dataPath), "ProjectSLanguageContract", "json");
        if (string.IsNullOrWhiteSpace(path)) return;
        ProjectSLocalizationBuildProcessor.WriteJson(path, json);
        Debug.Log("[Localization] Language contract exported: " + path);
    }

    public static string CreateJson(ProjectSLanguageCatalog catalog)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        string[] errors = catalog.GetConfigurationErrors().ToArray();
        if (errors.Length > 0)
            throw new InvalidOperationException("Fix the language catalog before exporting:\n" + string.Join("\n", errors));
        var languages = catalog.Languages.OrderBy(language => language.Code, StringComparer.Ordinal).ToArray();
        var contract = new LanguageContract
        {
            defaultLanguageCode = catalog.DefaultLanguageCode,
            releasedLanguageCodes = languages.Where(language => language.State == ProjectSLanguageState.Released)
                .Select(language => language.Code).ToArray(),
            developmentLanguageCodes = languages.Where(language => language.State == ProjectSLanguageState.Development)
                .Select(language => language.Code).ToArray(),
            languages = languages.Select(language => new Language
            {
                code = language.Code, nativeName = language.NativeName,
                localeCode = language.Locale != null ? language.Locale.Identifier.Code : language.Code,
                state = language.State == ProjectSLanguageState.Released ? "released" : "development",
                fallbackCode = language.FallbackCode,
                aliases = language.Aliases?.OrderBy(alias => alias, StringComparer.Ordinal).ToArray() ?? Array.Empty<string>(),
                rightToLeft = language.RightToLeft
            }).ToArray()
        };
        return JsonUtility.ToJson(contract, true).Replace("\r\n", "\n") + "\n";
    }

    public static bool MatchesJson(ProjectSLanguageCatalog catalog, string json) =>
        JsonUtility.ToJson(JsonUtility.FromJson<LanguageContract>(json)) ==
        JsonUtility.ToJson(JsonUtility.FromJson<LanguageContract>(CreateJson(catalog)));

    [Serializable]
    sealed class LanguageContract
    {
        public int schemaVersion = 1;
        public string defaultLanguageCode;
        public string[] releasedLanguageCodes, developmentLanguageCodes;
        public Language[] languages;
    }

    [Serializable]
    sealed class Language
    {
        public string code, nativeName, localeCode, state, fallbackCode;
        public string[] aliases;
        public bool rightToLeft;
    }
}
