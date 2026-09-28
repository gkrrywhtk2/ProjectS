using System;
using System.Globalization;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Produces one store-safe identity for every player build. CI can pin either
/// value, while local builds remain unique and require no inspector edits.
/// </summary>
public sealed class ProjectSBuildIdentityProcessor : IPreprocessBuildWithReport
{
    public const string AppVersionEnvironmentVariable = "PROJECTS_APP_VERSION";
    public const string BuildNumberEnvironmentVariable = "PROJECTS_BUILD_NUMBER";
    public const string DeploymentEnvironmentVariable = "PROJECTS_ENVIRONMENT";

    static readonly DateTime BuildNumberEpochUtc =
        new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        DateTime utcNow = DateTime.UtcNow;
        string appVersion = ResolveAppVersion(
            Environment.GetEnvironmentVariable(AppVersionEnvironmentVariable),
            utcNow);
        int buildNumber = ResolveBuildNumber(
            Environment.GetEnvironmentVariable(BuildNumberEnvironmentVariable),
            utcNow);

        ProjectSBackendSettings settings = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>(
            "Assets/Resources/ProjectSBackendSettings.asset");
        if (settings == null)
            throw new BuildFailedException("ProjectS backend settings are required for a player build.");

        string deploymentEnvironment = ResolveDeploymentEnvironment(
            Environment.GetEnvironmentVariable(DeploymentEnvironmentVariable),
            settings.Environment);

        PlayerSettings.bundleVersion = appVersion;
        PlayerSettings.iOS.buildNumber = buildNumber.ToString(CultureInfo.InvariantCulture);
        PlayerSettings.Android.bundleVersionCode = buildNumber;
        settings.SetGeneratedBuildIdentity(deploymentEnvironment, buildNumber);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();

        Debug.Log(
            $"[ProjectSBuild] target={report.summary.platform}, " +
            $"version={appVersion}, build={buildNumber}, environment={deploymentEnvironment}");
    }

    public static string ResolveAppVersion(string configuredValue, DateTime utcNow)
    {
        string candidate = string.IsNullOrWhiteSpace(configuredValue)
            ? utcNow.ToUniversalTime().ToString("yyyy.M.d", CultureInfo.InvariantCulture)
            : configuredValue.Trim();
        if (candidate.Split('.').Length != 3
            || !Version.TryParse(candidate, out Version parsed)
            || parsed.Major < 0
            || parsed.Minor < 0
            || parsed.Build < 0)
        {
            throw new BuildFailedException(
                $"{AppVersionEnvironmentVariable} must be a three-part numeric version.");
        }

        return $"{parsed.Major}.{parsed.Minor}.{parsed.Build}";
    }

    public static int ResolveBuildNumber(string configuredValue, DateTime utcNow)
    {
        if (!string.IsNullOrWhiteSpace(configuredValue))
        {
            if (int.TryParse(
                    configuredValue.Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int configuredBuild)
                && configuredBuild > 0)
            {
                return configuredBuild;
            }

            throw new BuildFailedException(
                $"{BuildNumberEnvironmentVariable} must be a positive 32-bit integer.");
        }

        double elapsedSeconds = (utcNow.ToUniversalTime() - BuildNumberEpochUtc).TotalSeconds;
        if (elapsedSeconds < 1 || elapsedSeconds > int.MaxValue)
            throw new BuildFailedException("The generated build number is outside the supported range.");

        return checked((int)Math.Floor(elapsedSeconds));
    }

    public static string ResolveDeploymentEnvironment(string configuredValue, string fallbackValue)
    {
        string candidate = string.IsNullOrWhiteSpace(configuredValue)
            ? fallbackValue
            : configuredValue;
        string normalized = ProjectSClientPlatform.NormalizeEnvironment(candidate);
        if (string.Equals(normalized, ProjectSClientPlatform.Unknown, StringComparison.Ordinal))
        {
            throw new BuildFailedException(
                $"{DeploymentEnvironmentVariable} must contain only lowercase letters, digits, or hyphens.");
        }

        return normalized;
    }
}
