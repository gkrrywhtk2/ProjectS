using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

/// <summary>Explicit, repeatable local onboarding. Never deploys or rewrites existing translations.</summary>
[InitializeOnLoad]
public static class ProjectSPortugueseOnboarding
{
    const string RequestPath = "Library/PortugueseLocalization.request";
    public const string Output = "Logs/PortugueseLocalization";
    static readonly string[] Codes = { "pt-PT", "pt-BR" };
    static double nextPoll;
    [Serializable] public sealed class Translation { public string table, key, portugal, brazil; }
    [Serializable] public sealed class Document { public Translation[] entries; }
    static ProjectSPortugueseOnboarding() { EditorApplication.update += Poll; }
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll || !File.Exists(RequestPath)) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string mode = File.ReadAllText(RequestPath).Trim(); File.Delete(RequestPath);
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/active.json", JsonUtility.ToJson(new ActiveStep { mode = mode, startedUtc = DateTime.UtcNow.ToString("O") }));
        try
        {
            if (mode == "register") Register();
            else if (mode == "import") Import(false);
            else if (mode == "pilot") Import(true);
            else if (mode == "prepare") foreach (string code in Codes) ProjectSTypographyFontBuilder.PrepareLocale(code);
            else if (mode == "candidate")
            {
                Import(false);
                var catalog = ProjectSLanguageCatalog.Load(); var serialized = new SerializedObject(catalog);
                var languages = serialized.FindProperty("languages");
                for (int i = 0; i < languages.arraySize; i++)
                    if (Codes.Contains(languages.GetArrayElementAtIndex(i).FindPropertyRelative("code").stringValue))
                        languages.GetArrayElementAtIndex(i).FindPropertyRelative("state").enumValueIndex = 1;
                serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(catalog);
                ProjectSLocalizationContentBuilder.Generate();
                ProjectSTypographyFontBuilder.Build();
                MailRewardCatalogBuilder.Rebuild();
            }
            else if (mode == "capture") ProjectSPortugueseValidation.Capture();
            else if (mode == "inspect") ProjectSPortugueseValidation.Inspect();
            else if (mode == "cleanup-previews") ProjectSRegressionFailureValidation.CleanupValidationPreviews();
            else if (mode == "preflight")
            {
                ProjectSGlobalTypographyAudit.Run();
                File.WriteAllText(Output + "/font-preflight.json", JsonUtility.ToJson(new FontPreflight {
                    errors = ProjectSGlobalTypographyAudit.VerifyPreparedFonts().ToArray() }, true));
                File.WriteAllText(Output + "/localization-validation.json", ProjectSLocalizationBuildProcessor.CreateReportJson(ProjectSLocalizationValidator.Validate()));
            }
            else if (mode == "export-ios") ExportIos();
            else if (mode == "verify-export")
            {
                var report = JsonUtility.FromJson<IosResult>(File.ReadAllText(Output + "/ios-export.json"));
                if (report.result != "Succeeded" || !Directory.Exists(report.output + "/Unity-iPhone.xcodeproj"))
                    throw new InvalidOperationException("The local iOS export is incomplete.");
                if (AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>("Assets/Resources/ProjectSBackendSettings.asset") == null)
                    throw new InvalidOperationException("The original backend settings could not be reacquired after build unloading.");
            }
            else if (mode == "restore-editor")
            {
                // Original task baseline; the test runner temporarily enabled background execution.
                PlayerSettings.runInBackground = false;
                if (Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                    .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).Any(s => s.isDirty))
                    throw new InvalidOperationException("Preserve unsaved scenes before restoring Main.");
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            }
            else throw new ArgumentException("Unknown Portuguese onboarding mode: " + mode);
            File.WriteAllText(Output + "/" + mode + ".done", DateTime.UtcNow.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Output + "/" + mode + ".error.txt", e.ToString()); Debug.LogException(e); }
    }

    [Serializable] sealed class ActiveStep { public string mode, startedUtc; }
    [Serializable] sealed class FontPreflight { public string[] errors; }
    [Serializable] sealed class IosResult { public string result, output; public int errors, warnings; public double seconds; }

    static void ExportIos()
    {
        const string output = "Temp/PortugueseLocalization-iOS-20261107";
        if (Directory.Exists(output)) throw new IOException("Choose a fresh local export path; existing exports are preserved.");
        var backend = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>("Assets/Resources/ProjectSBackendSettings.asset");
        string backendJson = EditorJsonUtility.ToJson(backend);
        string version = PlayerSettings.bundleVersion, number = PlayerSettings.iOS.buildNumber, product = PlayerSettings.productName;
        int android = PlayerSettings.Android.bundleVersionCode;
        string identifier = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS);
        string environment = Environment.GetEnvironmentVariable("PROJECTS_ENVIRONMENT");
        string build = Environment.GetEnvironmentVariable("PROJECTS_BUILD_NUMBER");
        try
        {
            Environment.SetEnvironmentVariable("PROJECTS_ENVIRONMENT", "dev");
            if (int.TryParse(number, out int parsed) && parsed > 0) Environment.SetEnvironmentVariable("PROJECTS_BUILD_NUMBER", number);
            UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.BuildPlayerContent(out var content);
            if (!string.IsNullOrEmpty(content.Error)) throw new InvalidOperationException("Addressables build: " + content.Error);
            File.WriteAllText(Output + "/addressables.done", DateTime.UtcNow.ToString("O"));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.iOS, locationPathName = output, options = BuildOptions.Development });
            File.WriteAllText(Output + "/ios-export.json", JsonUtility.ToJson(new IosResult {
                result = report.summary.result.ToString(), output = output, errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings, seconds = report.summary.totalTime.TotalSeconds }, true));
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Local iOS export failed. See the build report.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PROJECTS_ENVIRONMENT", environment);
            Environment.SetEnvironmentVariable("PROJECTS_BUILD_NUMBER", build);
            PlayerSettings.bundleVersion = version; PlayerSettings.iOS.buildNumber = number;
            PlayerSettings.Android.bundleVersionCode = android; PlayerSettings.productName = product;
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, identifier);
            // Player builds can unload the original ScriptableObject reference.
            backend = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>("Assets/Resources/ProjectSBackendSettings.asset");
            EditorJsonUtility.FromJsonOverwrite(backendJson, backend);
            EditorUtility.SetDirty(backend); AssetDatabase.SaveAssetIfDirty(backend);
        }
    }

    public static void Register()
    {
        var catalog = ProjectSLanguageCatalog.Load(); var theme = UiTypographyTheme.Current;
        foreach (string code in Codes)
        {
            string name = code == "pt-PT" ? "Português (Portugal)" : "Português (Brasil)";
            string path = "Assets/_Locale/" + name + " (" + code + ").asset";
            var locale = AssetDatabase.LoadAssetAtPath<Locale>(path);
            if (locale == null)
            {
                locale = Locale.CreateLocale(code); locale.LocaleName = name;
                AssetDatabase.CreateAsset(locale, path); LocalizationEditorSettings.AddLocale(locale);
            }
            if (catalog.Find(code) == null)
            {
                var serialized = new SerializedObject(catalog); var languages = serialized.FindProperty("languages");
                int i = languages.arraySize++; var row = languages.GetArrayElementAtIndex(i);
                row.FindPropertyRelative("code").stringValue = code;
                row.FindPropertyRelative("nativeName").stringValue = name;
                row.FindPropertyRelative("localeAssetGuid").stringValue = AssetDatabase.AssetPathToGUID(path);
                row.FindPropertyRelative("state").enumValueIndex = 0;
                row.FindPropertyRelative("fallbackCode").stringValue = "en";
                row.FindPropertyRelative("rightToLeft").boolValue = false;
                var aliases = row.FindPropertyRelative("aliases"); aliases.arraySize = code == "pt-BR" ? 1 : 0;
                if (aliases.arraySize > 0) aliases.GetArrayElementAtIndex(0).stringValue = "pt";
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            if (!theme.localeProfiles.Any(p => p.locale == code))
            {
                // Independent prototype settings, shared approved Sen assets; no English screen overrides copied.
                var profile = JsonUtility.FromJson<UiTypographyTheme.LocaleProfile>(JsonUtility.ToJson(theme.GetProfile("en")));
                profile.locale = code; profile.allowUnregisteredRegionVariants = false;
                theme.localeProfiles.Add(profile); EditorUtility.SetDirty(theme);
            }
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            {
                if (collection.GetTable(new LocaleIdentifier(code)) != null) continue;
                string source = AssetDatabase.GetAssetPath(collection.GetTable(new LocaleIdentifier("en")));
                collection.AddNewTable(new LocaleIdentifier(code), source.Replace("_en.asset", "_" + code + ".asset"));
                AssetDatabase.SaveAssetIfDirty(collection);
            }
            AssetDatabase.SaveAssetIfDirty(locale);
        }
        AssetDatabase.SaveAssetIfDirty(catalog); AssetDatabase.SaveAssetIfDirty(theme);
        ProjectSLocalizationContentBuilder.Generate();
    }

    public static void Import(bool pilot)
    {
        var document = JsonUtility.FromJson<Document>(File.ReadAllText(Output + "/translations.json"));
        var collections = LocalizationEditorSettings.GetStringTableCollections().ToDictionary(c => c.TableCollectionName);
        var expected = collections.Values.SelectMany(c => c.SharedData.Entries.Select(e => (c.TableCollectionName, e.Key))).ToHashSet();
        var actual = document.entries.Select(e => (e.table, e.key)).ToArray();
        if (actual.Distinct().Count() != actual.Length || actual.Any(e => !expected.Contains(e)))
            throw new InvalidDataException("Duplicate or unknown translation keys.");
        if (!pilot && !expected.SetEquals(actual)) throw new InvalidDataException("Full translation key inventory differs from the original tables.");
        foreach (var row in document.entries)
        {
            if (string.IsNullOrWhiteSpace(row.portugal) || string.IsNullOrWhiteSpace(row.brazil))
                throw new InvalidDataException("Both regional translations are required: " + row.table + "/" + row.key);
            var collection = collections[row.table];
            var source = ((StringTable)collection.GetTable(new LocaleIdentifier("en"))).GetEntry(row.key);
            for (int i = 0; i < Codes.Length; i++)
            {
                var table = (StringTable)collection.GetTable(new LocaleIdentifier(Codes[i]));
                var entry = table.AddEntry(source.KeyId, i == 0 ? row.portugal : row.brazil);
                entry.IsSmart = source.IsSmart;
                EditorUtility.SetDirty(table);
            }
        }
        foreach (var collection in collections.Values)
            foreach (string code in Codes) AssetDatabase.SaveAssetIfDirty(collection.GetTable(new LocaleIdentifier(code)));
    }
}
