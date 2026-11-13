using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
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
        PlayerSettings.Android.useCustomKeystore = false;
        EditorUserBuildSettings.buildAppBundle = true;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? string.Empty);
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled)
                .Select(scene => scene.path).ToArray(),
            locationPathName = outputPath,
            target = BuildTarget.Android,
            options = BuildOptions.None
        });

        BuildSummary summary = report.summary;
        Debug.Log(
            $"[ProjectSGooglePlay] export={summary.result}; errors={summary.totalErrors}; " +
            $"package={packageName}; version={PlayerSettings.bundleVersion}; " +
            $"versionCode={PlayerSettings.Android.bundleVersionCode}; targetApi={targetApi}; " +
            $"closedTestBackend={closedTestBackend.ToString().ToLowerInvariant()}; output={outputPath}");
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

    static void ConfigureClosedTestScriptingDefine(bool enabled)
    {
        string existing = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        string[] symbols = existing.Split(';')
            .Where(symbol => !string.Equals(symbol, ClosedTestScriptingDefine, StringComparison.Ordinal))
            .ToArray();
        if (enabled)
            symbols = symbols.Concat(new[] { ClosedTestScriptingDefine }).ToArray();

        PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, string.Join(";", symbols));
    }
}
