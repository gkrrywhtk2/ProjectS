using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

// Copied into an isolated Unity project by Tools/GooglePlay/build.sh.
public static class ProjectSGooglePlayBatch
{
    const string DevPackageName = "com.ninedragonsgames.shootshoothero.dev";
    const string ProductionPackageName = "com.komopirates.shootshoothero";
    const string BuildFlavorEnvironmentVariable = "PROJECTS_GOOGLEPLAY_BUILD_FLAVOR";
    const string DeploymentEnvironmentVariable = "PROJECTS_ENVIRONMENT";
    const string ApplicationIdentityEnvironmentVariable = "PROJECTS_APPLICATION_IDENTITY";
    const string ClosedTestScriptingDefine = "PROJECTS_CLOSED_TEST_BUILD";
    // Every Play flavor talks to its backend (dev for closed-test, live for
    // production-live). Without it a release build runs fully offline.
    const string BackendScriptingDefine = "PROJECTS_BACKEND_BUILD";
    const int RequiredTargetApi = 36;

    public static void Build()
    {
        string outputPath = RequiredEnvironment("PROJECTS_GOOGLEPLAY_AAB_PATH");
        string buildFlavor = RequiredEnvironment(BuildFlavorEnvironmentVariable);
        string expectedPackageName;
        string expectedEnvironment;
        string expectedApplicationIdentity;
        bool closedTestBackend;
        switch (buildFlavor)
        {
            case "dev":
                expectedPackageName = DevPackageName;
                expectedEnvironment = "dev";
                expectedApplicationIdentity = "dev";
                // The .dev Play app is distributed as a release AAB too. Keep
                // internal-tester networking enabled so its guest handshake
                // runs outside the Editor and Unity Development builds.
                closedTestBackend = true;
                break;
            case "closed-test":
                expectedPackageName = ProductionPackageName;
                expectedEnvironment = "dev";
                expectedApplicationIdentity = "production";
                closedTestBackend = true;
                break;
            case "production-live":
                expectedPackageName = ProductionPackageName;
                expectedEnvironment = "live";
                expectedApplicationIdentity = "production";
                closedTestBackend = false;
                break;
            default:
                throw new BuildFailedException(
                    $"{BuildFlavorEnvironmentVariable} must be 'dev', 'closed-test', or 'production-live'.");
        }

        string actualEnvironment = RequiredEnvironment(DeploymentEnvironmentVariable);
        if (!string.Equals(actualEnvironment, expectedEnvironment, StringComparison.Ordinal))
            throw new BuildFailedException(
                $"Google Play flavor {buildFlavor} requires backend environment {expectedEnvironment}; " +
                $"found {actualEnvironment}.");

        string applicationIdentity = RequiredEnvironment(ApplicationIdentityEnvironmentVariable);
        if (!string.Equals(applicationIdentity, expectedApplicationIdentity, StringComparison.Ordinal))
            throw new BuildFailedException(
                $"Google Play flavor {buildFlavor} requires application identity {expectedApplicationIdentity}; " +
                $"found {applicationIdentity}.");

        // The Unity project settings still hold the legacy base ID. Select the
        // package per Play app in this isolated copy so the dev app keeps its
        // existing ID while the new production app uses the Komopirates ID.
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, expectedPackageName);
        ProjectSBuildIdentityProcessor.ConfigureMobileApplicationIdentity(
            BuildTarget.Android, applicationIdentity);

        string packageName = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        if (!string.Equals(packageName, expectedPackageName, StringComparison.Ordinal))
            throw new BuildFailedException(
                $"Android package name must be {expectedPackageName}; found {packageName ?? "<empty>"}.");

        string settingsPath = Path.Combine(
            Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty,
            "ProjectSettings", "ProjectSettings.asset");
        Match targetMatch = Regex.Match(File.ReadAllText(settingsPath),
            @"(?m)^\s*AndroidTargetSdkVersion:\s*(\d+)\s*$");
        if (!targetMatch.Success || !int.TryParse(targetMatch.Groups[1].Value, out int targetApi)
            || targetApi < RequiredTargetApi)
        {
            throw new BuildFailedException(
                $"AndroidTargetSdkVersion must be {RequiredTargetApi} or later for Google Play.");
        }

        // Keep the upload-key secret out of Unity's generated Gradle files. The
        // outer build script signs the unsigned release bundle with jarsigner.
        ConfigureClosedTestScriptingDefine(closedTestBackend);
        // Store builds hide the "=" test tools. This runs in the isolated copy,
        // so the developer's own scenes keep their editor test tools.
        // PROJECTS_KEEP_TEST_TOOLS=1 is an explicit opt-out for builds whose test tools
        // (the Button_Menu cheat UI) the developer manages by hand in the scene.
        bool keepTestTools = Environment.GetEnvironmentVariable("PROJECTS_KEEP_TEST_TOOLS") == "1";
        if (keepTestTools)
            Debug.LogWarning("PROJECTS_KEEP_TEST_TOOLS=1: this bundle ships WITH the in-game test tools/cheats.");
        else if (!string.Equals(buildFlavor, "dev", StringComparison.Ordinal)) ForceReleaseBuildInScenes();
        // Every distributed flavor needs the same native login bridge. The
        // isolated project receives the environment-specific Web audience.
        bool googleAuth = PrepareAndroidGoogleAuth();
        if (string.Equals(expectedEnvironment, "dev", StringComparison.Ordinal))
            ConfigureDevelopmentTestAds();
        PlayerSettings.Android.useCustomKeystore = false;
        EditorUserBuildSettings.buildAppBundle = true;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? string.Empty);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled)
                .Select(scene => scene.path).ToArray(),
            locationPathName = outputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None,
            // PlayerSettings define changes made in batch mode may not take
            // effect until an Editor reload. Supply player-side symbols
            // explicitly so a release cannot silently lose its backend or
            // native Google login after the isolated project is copied.
            extraScriptingDefines = closedTestBackend
                ? new[] { BackendScriptingDefine, ClosedTestScriptingDefine, "PROJECTS_ANDROID_GOOGLE_AUTH" }
                : new[] { BackendScriptingDefine, "PROJECTS_ANDROID_GOOGLE_AUTH" }
        });

        BuildSummary summary = report.summary;
        Debug.Log(
            $"[ProjectSGooglePlay] export={summary.result}; errors={summary.totalErrors}; " +
            $"package={packageName}; version={PlayerSettings.bundleVersion}; " +
            $"versionCode={PlayerSettings.Android.bundleVersionCode}; targetApi={targetApi}; " +
            $"closedTestBackend={closedTestBackend.ToString().ToLowerInvariant()}; " +
            $"googleAuth={googleAuth.ToString().ToLowerInvariant()}; output={outputPath}");
        if (summary.result != BuildResult.Succeeded || summary.totalErrors != 0 || !File.Exists(outputPath))
            throw new BuildFailedException("Google Play Android App Bundle build failed.");
    }

    static string RequiredEnvironment(string name, bool preserveWhitespace = false)
    {
        string value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new BuildFailedException($"Set {name} before building the Google Play bundle.");
        return preserveWhitespace ? value : value.Trim();
    }

    static void ForceReleaseBuildInScenes()
    {
        int found = 0;
        foreach (EditorBuildSettingsScene buildScene in EditorBuildSettings.scenes.Where(scene => scene.enabled))
        {
            var scene = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Single);
            bool changed = false;
            foreach (TestToolsManager manager in UnityEngine.Object.FindObjectsByType<TestToolsManager>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var serialized = new SerializedObject(manager);
                SerializedProperty release = serialized.FindProperty("releaseBuild");
                if (release == null) throw new BuildFailedException("TestToolsManager.releaseBuild is missing.");
                release.boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(manager);
                found++;
                changed = true;
            }
            if (changed && !EditorSceneManager.SaveScene(scene))
                throw new BuildFailedException($"Could not save {buildScene.path} with release test tools off.");
        }
        if (found == 0)
            throw new BuildFailedException("No TestToolsManager was found; refusing a store build with test tools.");
    }

    // Adds the Android Google sign-in bridge and OAuth web client ID to the
    // isolated copy. Missing configuration fails the build rather than
    // silently shipping a DEV app without Google login.
    static bool PrepareAndroidGoogleAuth()
    {
        string clientId = Environment.GetEnvironmentVariable("PROJECTS_GOOGLE_WEB_CLIENT_ID");
        if (string.IsNullOrWhiteSpace(clientId))
            throw new BuildFailedException("Set the selected environment's Google Web OAuth client ID for the Play build.");
        var config = new GoogleAndroidAuthConfiguration { enabled = true, serverClientId = clientId.Trim() };
        if (!config.IsValid())
            throw new BuildFailedException("PROJECTS_GOOGLE_WEB_CLIENT_ID is not a valid Web OAuth client ID.");
        const string resource = "Assets/Resources/ProjectSAndroidGoogleAuth.json";
        const string plugin = "Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib";
        const string source = "Tools/AndroidGoogleAuth/auth";
        File.WriteAllText(resource, JsonUtility.ToJson(config));
        string[] files = { "build.gradle", "consumer-rules.pro", "src/main/AndroidManifest.xml",
            "src/main/java/com/projects/auth/GoogleAuthBridge.java", "src/main/java/com/projects/auth/SecureSessionStore.java" };
        foreach (string file in files)
        {
            string destination = Path.Combine(plugin, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(Path.Combine(source, file), destination, true);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        string existing = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        if (!existing.Split(';').Contains("PROJECTS_ANDROID_GOOGLE_AUTH"))
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android,
                string.IsNullOrEmpty(existing) ? "PROJECTS_ANDROID_GOOGLE_AUTH" : existing + ";PROJECTS_ANDROID_GOOGLE_AUTH");
        return true;
    }

    static void ConfigureDevelopmentTestAds()
    {
        // These edits happen only in the isolated build project. They preserve
        // the production App ID and rewarded unit in the source project.
        const string sampleAndroidAppId = "ca-app-pub-3940256099942544~3347511713";
        const string sampleAndroidRewardedUnit = "ca-app-pub-3940256099942544/5224354917";
        SetSerializedString("Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset",
            "adMobAndroidAppId", sampleAndroidAppId);
        SetSerializedString("Assets/Resources/RewardedAdSettings.asset",
            "androidAdUnitId", sampleAndroidRewardedUnit);
        AssetDatabase.SaveAssets();
        Debug.Log("[ProjectSGooglePlay] development Android test ad IDs configured");
    }

    static void SetSerializedString(string path, string propertyName, string value)
    {
        UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null) throw new BuildFailedException($"Missing required ad settings: {path}");
        var serialized = new SerializedObject(asset);
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property == null || property.propertyType != SerializedPropertyType.String)
            throw new BuildFailedException($"Missing ad setting {propertyName} in {path}");
        property.stringValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    static void ConfigureClosedTestScriptingDefine(bool enabled)
    {
        string existing = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        string[] symbols = existing.Split(';')
            .Where(symbol => !string.Equals(symbol, ClosedTestScriptingDefine, StringComparison.Ordinal))
            .ToArray();
        symbols = symbols.Where(symbol => !string.Equals(symbol, BackendScriptingDefine, StringComparison.Ordinal))
            .Concat(new[] { BackendScriptingDefine }).ToArray();
        if (enabled)
            symbols = symbols.Concat(new[] { ClosedTestScriptingDefine }).ToArray();

        PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, string.Join(";", symbols));
    }
}
