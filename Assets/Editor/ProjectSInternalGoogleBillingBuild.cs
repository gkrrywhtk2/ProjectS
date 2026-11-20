using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Separate isolated build for Google-authenticated billing trials. Server
/// authorization and purchase fencing must be deployed and verified separately.
/// </summary>
public static class ProjectSInternalGoogleBillingBuild
{
    const string Resource = "Assets/Resources/ProjectSAndroidGoogleAuth.json";
    const string Plugin = "Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib";
    const string Package = GoogleLiveBillingTestPolicy.ProductionPackage;
    const string DevelopmentPackage = "com.ninedragonsgames.shootshoothero.dev";
    static bool building;
    internal static bool IsBuilding => building;

    public static void Build()
    {
        if (building || Environment.GetEnvironmentVariable("PROJECTS_INTERNAL_GOOGLE_BILLING_TEST_BUILD") != "1")
            throw new BuildFailedException("An explicit Google billing trial build flag is required.");
        string root = FullPath("PROJECTS_INTERNAL_GOOGLE_BILLING_ISOLATED_ROOT");
        string config = FullPath("PROJECTS_INTERNAL_GOOGLE_BILLING_CONFIG");
        string output = FullPath("PROJECTS_INTERNAL_GOOGLE_BILLING_AAB");
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        ValidatePaths(project, root, config, output);
        if (Environment.GetEnvironmentVariable("PROJECTS_ENVIRONMENT") != "live"
            || Environment.GetEnvironmentVariable("PROJECTS_APPLICATION_IDENTITY") != "production"
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PROJECTS_BUILD_NUMBER")))
            throw new BuildFailedException("Explicit live, production and unique build number settings are required.");
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("The isolated editor must use the Android build target.");
        ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android),
            File.Exists("Assets/Resources/ProjectSInternalBillingTest.json"));
        if (File.Exists(Resource) || Directory.Exists(Plugin))
            throw new BuildFailedException("Remove pre-existing trial resources before building.");
        var settings = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>("Assets/Resources/ProjectSBackendSettings.asset");
        ValidateConfiguration(settings, File.ReadAllText(config));
        string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        if (identifier != Package && identifier != DevelopmentPackage)
            throw new BuildFailedException("The configured Android package is unexpected.");
        string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length != 2 || scenes[0] != "Assets/Scenes/BackendStartup.unity" || scenes[1] != "Assets/Scenes/Main.unity")
            throw new BuildFailedException("The expected startup and Main scenes are required.");
        bool previousBundle = EditorUserBuildSettings.buildAppBundle;
        bool copiedResource = false, copiedPlugin = false;
        try
        {
            File.Copy(config, Resource, false);
            copiedResource = true;
            copiedPlugin = true;
            CopyNativeLibrary();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EditorUserBuildSettings.buildAppBundle = true;
            building = true;
            DiscardPreviousAndroidPackageData();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = output, target = BuildTarget.Android, options = BuildOptions.None,
                extraScriptingDefines = new[] { "PROJECTS_ANDROID_GOOGLE_AUTH", "PROJECTS_INTERNAL_GOOGLE_BILLING_TEST" }
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("The Google billing trial Android bundle build failed.");
            try { VerifyBundleResources(output, Environment.GetEnvironmentVariable("PROJECTS_GOOGLE_WEB_CLIENT_ID")); }
            catch (Exception error)
            {
                // Preserve rejected evidence without leaving an uploadable AAB at the expected output path.
                if (File.Exists(output)) File.Move(output, output + ".rejected." + Guid.NewGuid().ToString("N"));
                throw new BuildFailedException("The Google billing trial bundle failed resource isolation checks: " + error.Message);
            }
        }
        finally
        {
            building = false;
            EditorUserBuildSettings.buildAppBundle = previousBundle;
            if (copiedResource && File.Exists(Resource) && !AssetDatabase.DeleteAsset(Resource))
            { File.Delete(Resource); if (File.Exists(Resource + ".meta")) File.Delete(Resource + ".meta"); }
            if (copiedPlugin && Directory.Exists(Plugin) && !AssetDatabase.DeleteAsset(Plugin))
            { Directory.Delete(Plugin, true); if (File.Exists(Plugin + ".meta")) File.Delete(Plugin + ".meta"); }
        }
    }

    internal static void ValidatePreprocess(BuildReport report, ProjectSBackendSettings settings, string environment)
    {
        if (!building || report.summary.platform != BuildTarget.Android
            || (report.summary.options & BuildOptions.Development) != 0 || !EditorUserBuildSettings.buildAppBundle
            || environment != "live" || Environment.GetEnvironmentVariable("PROJECTS_INTERNAL_GOOGLE_BILLING_TEST_BUILD") != "1"
            || Environment.GetEnvironmentVariable("PROJECTS_APPLICATION_IDENTITY") != "production"
            || File.Exists("Assets/Resources/ProjectSInternalBillingTest.json") || !Directory.Exists(Plugin))
            throw new BuildFailedException("The Google billing trial build context is invalid.");
        ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), false);
        if (!File.Exists(Resource)) throw new BuildFailedException("The Google OAuth configuration is missing.");
        ValidateConfiguration(settings, File.ReadAllText(Resource));
    }

    static void ValidateConfiguration(ProjectSBackendSettings settings, string json)
    {
        if (settings == null || !settings.IsEnvironmentConfigured("live"))
            throw new BuildFailedException("The live backend profile is incomplete.");
        try
        {
            var config = JsonUtility.FromJson<GoogleAndroidAuthConfiguration>(json);
            if (config?.IsValid() != true || config.serverClientId != Environment.GetEnvironmentVariable("PROJECTS_GOOGLE_WEB_CLIENT_ID"))
                throw new InvalidOperationException();
        }
        catch (Exception) { throw new BuildFailedException("The Google OAuth audience is missing or does not match."); }
    }

    static void CopyNativeLibrary()
    {
        const string source = "Tools/AndroidGoogleAuth/auth";
        string[] files = { "build.gradle", "consumer-rules.pro", "src/main/AndroidManifest.xml",
            "src/main/java/com/projects/auth/GoogleAuthBridge.java", "src/main/java/com/projects/auth/SecureSessionStore.java" };
        foreach (string file in files)
        {
            string destination = Path.Combine(Plugin, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(Path.Combine(source, file), destination, false);
        }
    }

    static void DiscardPreviousAndroidPackageData()
    {
        // Unity may leave removed Resources in an incremental Gradle assets
        // directory. It is regenerated from the current build's asset graph.
        const string path = "Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/src/main/assets/bin/Data";
        if (!Directory.Exists(path)) return;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new BuildFailedException("The generated Android asset directory must not be a symbolic link.");
        Directory.Delete(path, true);
    }

    internal static void VerifyBundleResources(string bundle, string audience)
    {
        if (string.IsNullOrWhiteSpace(audience)) throw new InvalidDataException("The OAuth audience is missing.");
        // Unity serializes a TextAsset name followed by NUL. The longer
        // ProjectSInternalBillingTestConfig type name remains in metadata and
        // must not be mistaken for the fixed-identity Resources asset.
        byte[] forbidden = Encoding.UTF8.GetBytes("ProjectSInternalBillingTest\0");
        byte[] config = Encoding.UTF8.GetBytes("ProjectSAndroidGoogleAuth");
        byte[] expectedAudience = Encoding.UTF8.GetBytes(audience);
        bool foundConfig = false, foundAudience = false;
        using var archive = ZipFile.OpenRead(bundle);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!entry.FullName.StartsWith("base/assets/bin/Data/", StringComparison.Ordinal)) continue;
            using Stream stream = entry.Open();
            byte[] buffer = new byte[65536 + Math.Max(forbidden.Length, Math.Max(config.Length, expectedAudience.Length))];
            int carry = 0, read;
            while ((read = stream.Read(buffer, carry, 65536)) > 0)
            {
                int count = carry + read;
                if (Contains(buffer, count, forbidden)) throw new InvalidDataException("Fixed-identity trial resources are present.");
                foundConfig |= Contains(buffer, count, config);
                foundAudience |= Contains(buffer, count, expectedAudience);
                carry = Math.Min(count, buffer.Length - 65536);
                Buffer.BlockCopy(buffer, count - carry, buffer, 0, carry);
            }
        }
        if (!foundConfig || !foundAudience) throw new InvalidDataException("Google OAuth trial resources are missing.");
    }

    static bool Contains(byte[] buffer, int count, byte[] pattern)
    {
        for (int i = 0; i <= count - pattern.Length; i++)
        {
            int j = 0;
            while (j < pattern.Length && buffer[i + j] == pattern[j]) j++;
            if (j == pattern.Length) return true;
        }
        return false;
    }

    static string FullPath(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
            throw new BuildFailedException(name + " must be an absolute path.");
        return Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar);
    }

    internal static void ValidatePaths(string project, string root, string config, string output)
    {
        if (!root.StartsWith("/private/tmp/projects-internal-google-billing-", StringComparison.Ordinal)
            || Path.GetDirectoryName(root) != "/private/tmp" || project != Path.Combine(root, "ProjectS")
            || config != Path.Combine(root, "oauth.json") || Path.GetDirectoryName(output) != Path.Combine(root, "output")
            || !output.EndsWith(".aab", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(project)
            || !Directory.Exists(Path.GetDirectoryName(output)) || !File.Exists(config) || File.Exists(output))
            throw new BuildFailedException("Use an isolated Google billing workspace and a new output AAB.");
        foreach (string path in new[] { root, project, config, Path.GetDirectoryName(output) })
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new BuildFailedException("The isolated workspace must not use symbolic links.");
    }
}
