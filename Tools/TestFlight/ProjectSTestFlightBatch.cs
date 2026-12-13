using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using UnityEditor.SceneManagement;
using UnityEngine;

// Copied into the isolated Unity project by build.sh.
public static class ProjectSTestFlightBatch
{
    [Serializable]
    sealed class LiveAdsConfiguration
    {
        public int schemaVersion;
        public string appId;
        public string rewardedAdUnitId;
    }

    public static void Export()
    {
        var output = Environment.GetEnvironmentVariable("PROJECTS_TESTFLIGHT_XCODE_PATH");
        if (string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException("Set PROJECTS_TESTFLIGHT_XCODE_PATH.");

        string environment = Environment.GetEnvironmentVariable("PROJECTS_ENVIRONMENT") ?? "dev";
        bool live = environment == "live";
        string selectedProfile = Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE");
        bool productionAds = selectedProfile == "ios-live";
        bool refundQa = selectedProfile == "ios-live-refund-qa";
        if (environment != "dev" && !live)
            throw new BuildFailedException("TestFlight environment must be dev or live.");
        if (live)
        {
            string bundle = Environment.GetEnvironmentVariable("PROJECTS_IOS_APPLICATION_ID");
            if ((selectedProfile != "ios-live-testflight" && !productionAds && !refundQa)
                || bundle != "com.komopirates.shootshoothero")
                throw new BuildFailedException("An official LIVE iOS profile and bundle ID are required.");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundle);
            // Keep the official app's TestFlight and App Store device families identical.
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
            ForceReleaseBuildInScenes();
        }
        else if (!string.IsNullOrEmpty(selectedProfile))
        {
            string bundle = Environment.GetEnvironmentVariable("PROJECTS_IOS_APPLICATION_ID");
            if (selectedProfile != "ios-dev" || bundle != "com.ninedragonsgames.shootshoothero.dev")
                throw new BuildFailedException("The DEV TestFlight profile and DEV bundle ID are required.");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, bundle);
        }
        // The App Store candidate uses the same production IDs on TestFlight
        // and after release. Internal-only builds use Google's sample IDs.
        ConfigureAds(productionAds);

        var summary = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
            locationPathName = output,
            target = BuildTarget.iOS,
            options = live ? BuildOptions.None : BuildOptions.Development,
            // In batch mode, changing PlayerSettings defines immediately before
            // BuildPlayer may not recompile scripts. This defines the backend
            // symbol for the player itself without mutating the source editor.
            extraScriptingDefines = refundQa
                ? new[] { "PROJECTS_BACKEND_BUILD", "PROJECTS_IOS_REFUND_QA" }
                : live ? new[] { "PROJECTS_BACKEND_BUILD" } : Array.Empty<string>()
        }).summary;
        Debug.Log($"[ProjectSTestFlight] export={summary.result}; errors={summary.totalErrors}");
        if (summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("TestFlight Unity export failed.");
        if (!string.IsNullOrEmpty(selectedProfile))
            Debug.Log($"[ProjectSTestFlight] profile={selectedProfile}; environment={environment}; " +
                      $"applicationId={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS)}; " +
                      $"developmentBuild={(live ? "false" : "true")}; backendEnabled=true; testAds={(!productionAds ? "true" : "false")}");
    }

    static void ConfigureAds(bool live)
    {
        string appId = "ca-app-pub-3940256099942544~1458002511";
        string unitId = "ca-app-pub-3940256099942544/1712485313";
        if (live)
        {
            const string path = "ProjectSettings/ProjectSIosLiveAds.json";
            if (!File.Exists(path)) throw new BuildFailedException("iOS LIVE AdMob settings are missing.");
            LiveAdsConfiguration ads;
            try { ads = JsonUtility.FromJson<LiveAdsConfiguration>(File.ReadAllText(path)); }
            catch (Exception) { throw new BuildFailedException("iOS LIVE AdMob settings are invalid."); }
            const string samplePublisher = "ca-app-pub-3940256099942544";
            if (ads?.schemaVersion != 1
                || !Regex.IsMatch(ads.appId ?? "", @"^ca-app-pub-\d{16}~\d+$")
                || !Regex.IsMatch(ads.rewardedAdUnitId ?? "", @"^ca-app-pub-\d{16}/\d+$")
                || ads.appId.StartsWith(samplePublisher, StringComparison.Ordinal)
                || ads.rewardedAdUnitId.StartsWith(samplePublisher, StringComparison.Ordinal)
                || ads.appId.Split('~')[0] != ads.rewardedAdUnitId.Split('/')[0])
                throw new BuildFailedException("iOS LIVE requires matching production AdMob IDs.");
            appId = ads.appId;
            unitId = ads.rewardedAdUnitId;
        }
        SetSerializedString("Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset",
            "adMobIOSAppId", appId);
        SetSerializedString("Assets/Resources/RewardedAdSettings.asset",
            "iosAdUnitId", unitId);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ProjectSIosAds] appId={appId}; rewardedAdUnitId={unitId}; production={(live ? "true" : "false")}");
    }

    static void SetSerializedString(string path, string propertyName, string value)
    {
        var asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null) throw new BuildFailedException($"Missing required ad settings: {path}");
        var serialized = new SerializedObject(asset);
        var property = serialized.FindProperty(propertyName);
        if (property == null || property.propertyType != SerializedPropertyType.String)
            throw new BuildFailedException($"Missing ad setting {propertyName} in {path}");
        property.stringValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    static void ForceReleaseBuildInScenes()
    {
        int found = 0;
        foreach (var buildScene in EditorBuildSettings.scenes.Where(scene => scene.enabled))
        {
            var scene = EditorSceneManager.OpenScene(buildScene.path, OpenSceneMode.Single);
            bool changed = false;
            foreach (var manager in UnityEngine.Object.FindObjectsByType<TestToolsManager>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var serialized = new SerializedObject(manager);
                var release = serialized.FindProperty("releaseBuild");
                if (release == null) throw new BuildFailedException("TestToolsManager.releaseBuild is missing.");
                release.boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(manager);
                found++;
                changed = true;
            }
            if (changed && !EditorSceneManager.SaveScene(scene))
                throw new BuildFailedException($"Could not disable test tools in {buildScene.path}.");
        }
        if (found == 0) throw new BuildFailedException("No TestToolsManager was found in the build scenes.");
    }

    // EDM generates the Podfile at 40 and installs at 50. Use its CDN before installation.
    [PostProcessBuild(45)]
    public static void UseCocoaPodsCdn(BuildTarget target, string output)
    {
        if (target != BuildTarget.iOS) return;
        var podfile = Path.Combine(output, "Podfile");
        bool pinnedProfile = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE"));
        if (!File.Exists(podfile))
        {
            if (pinnedProfile) throw new BuildFailedException("The iOS TestFlight Podfile is missing.");
            return;
        }

        const string legacy = "source 'https://github.com/CocoaPods/Specs'";
        const string cdn = "source 'https://cdn.cocoapods.org/'";
        var lines = File.ReadAllLines(podfile);
        if (lines.Contains(legacy))
        {
            var updated = lines.Where(line => line != legacy);
            if (!lines.Contains(cdn)) updated = new[] { cdn }.Concat(updated);
            File.WriteAllLines(podfile, updated);
        }
        if (pinnedProfile)
        {
            // EDM runs pod install at order 50. Seed its lock first so an
            // ordinary build cannot silently pick a newer compatible SDK.
            string root = Directory.GetParent(Application.dataPath)?.FullName ?? string.Empty;
            string pinned = Path.Combine(root, "Tools", "TestFlight", "Podfile.lock");
            if (!File.Exists(pinned)) throw new BuildFailedException("The pinned iOS TestFlight Podfile.lock is missing.");
            File.Copy(pinned, Path.Combine(output, "Podfile.lock"), true);
            Debug.Log("[ProjectSTestFlight] seeded pinned iOS TestFlight Podfile.lock");
        }
    }
}
