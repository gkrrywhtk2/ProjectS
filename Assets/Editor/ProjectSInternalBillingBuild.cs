using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Explicit isolated Android billing trial. Server identity and network fences
/// remain mandatory: this build path does not authenticate a device.
/// </summary>
public static class ProjectSInternalBillingBuild
{
    const string Symbol = "PROJECTS_INTERNAL_BILLING_TEST";
    const string ResourcePath = "Assets/Resources/ProjectSInternalBillingTest.json";
    const string Package = "com.ninedragonsgames.shootshoothero";
    static bool building;
    internal static bool IsBuilding => building;

    // Invoke only in an isolated project copy after the server and IP fences
    // have been verified. Never use global scripting defines for this build.
    public static void Build()
    {
        if (building || Environment.GetEnvironmentVariable("PROJECTS_INTERNAL_BILLING_TEST_BUILD") != "1")
            throw new BuildFailedException("An explicit internal billing test build flag is required.");
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string root = RequiredFullPath("PROJECTS_INTERNAL_BILLING_ISOLATED_ROOT");
        string configPath = RequiredFullPath("PROJECTS_INTERNAL_BILLING_CONFIG");
        string output = RequiredFullPath("PROJECTS_INTERNAL_BILLING_AAB");
        ValidatePaths(project, root, configPath, output);
        if (Environment.GetEnvironmentVariable("PROJECTS_ENVIRONMENT") != "live"
            || Environment.GetEnvironmentVariable("PROJECTS_APPLICATION_IDENTITY") != "production"
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PROJECTS_BUILD_NUMBER")))
            throw new BuildFailedException("Explicit live, production and unique build number settings are required.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("The isolated editor must use the Android build target.");
        ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), File.Exists(ResourcePath));
        if (File.Exists("Assets/Resources/ProjectSAndroidGoogleAuth.json")
            || Directory.Exists("Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib"))
            throw new BuildFailedException("The fixed-identity trial cannot include Google billing trial resources.");
        var settings = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>("Assets/Resources/ProjectSBackendSettings.asset");
        ValidateSettings(settings, File.ReadAllText(configPath));
        string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        if (identifier != Package && identifier != Package + ".dev")
            throw new BuildFailedException("The configured Android application identifier is unexpected.");
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length != 2 || scenes[0] != "Assets/Scenes/BackendStartup.unity" || scenes[1] != "Assets/Scenes/Main.unity")
            throw new BuildFailedException("The internal billing test requires the expected startup and Main scenes.");
        bool previousBundle = EditorUserBuildSettings.buildAppBundle;
        bool wroteResource = false;
        try
        {
            File.Copy(configPath, ResourcePath, false);
            wroteResource = true;
            AssetDatabase.ImportAsset(ResourcePath, ImportAssetOptions.ForceSynchronousImport);
            EditorUserBuildSettings.buildAppBundle = true;
            building = true;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = output, target = BuildTarget.Android,
                options = BuildOptions.None, extraScriptingDefines = new[] { Symbol }
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("The internal billing Android bundle build failed.");
        }
        finally
        {
            building = false;
            EditorUserBuildSettings.buildAppBundle = previousBundle;
            if (wroteResource && File.Exists(ResourcePath) && !AssetDatabase.DeleteAsset(ResourcePath))
            {
                File.Delete(ResourcePath);
                if (File.Exists(ResourcePath + ".meta")) File.Delete(ResourcePath + ".meta");
            }
        }
    }

    internal static void ValidatePreprocess(BuildReport report, ProjectSBackendSettings settings, string environment)
    {
        if (!building || report.summary.platform != BuildTarget.Android
            || (report.summary.options & BuildOptions.Development) != 0
            || !EditorUserBuildSettings.buildAppBundle || environment != "live"
            || Environment.GetEnvironmentVariable("PROJECTS_INTERNAL_BILLING_TEST_BUILD") != "1"
            || Environment.GetEnvironmentVariable("PROJECTS_APPLICATION_IDENTITY") != "production")
            throw new BuildFailedException("The internal billing test build context is invalid.");
        ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), false);
        if (!File.Exists(ResourcePath)) throw new BuildFailedException("The test identity is missing.");
        if (File.Exists("Assets/Resources/ProjectSAndroidGoogleAuth.json")
            || Directory.Exists("Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib"))
            throw new BuildFailedException("The fixed-identity trial cannot include Google billing trial resources.");
        ValidateSettings(settings, File.ReadAllText(ResourcePath));
    }

    static void ValidateSettings(ProjectSBackendSettings settings, string json)
    {
        if (settings == null || !settings.IsEnvironmentConfigured("live"))
            throw new BuildFailedException("The live backend profile is incomplete.");
        try
        {
            ProjectSInternalBillingTestConfig.Validate(JsonUtility.FromJson<ProjectSInternalBillingTestConfig>(json),
                "live", Package, settings.GetIdentityPoolIdForEnvironment("live"), settings.GetRegionForEnvironment("live"));
        }
        catch (Exception) { throw new BuildFailedException("The test identity configuration is invalid."); }
    }

    static string RequiredFullPath(string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
            throw new BuildFailedException(variable + " must be an absolute path.");
        return Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar);
    }

    internal static void ValidatePaths(string project, string root, string config, string output)
    {
        const string prefix = "/private/tmp/projects-internal-billing-";
        if (!root.StartsWith(prefix, StringComparison.Ordinal) || Path.GetDirectoryName(root) != "/private/tmp"
            || project != Path.Combine(root, "ProjectS") || config != Path.Combine(root, "identity.json")
            || Path.GetDirectoryName(output) != Path.Combine(root, "output")
            || !output.EndsWith(".aab", StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(project) || !Directory.Exists(Path.GetDirectoryName(output))
            || !File.Exists(config) || File.Exists(output))
            throw new BuildFailedException("Use an isolated /private/tmp/projects-internal-billing-* workspace and a new output AAB.");
        foreach (string path in new[] { root, project, config, Path.GetDirectoryName(output) })
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new BuildFailedException("The isolated workspace must not use symbolic links.");
    }
}
