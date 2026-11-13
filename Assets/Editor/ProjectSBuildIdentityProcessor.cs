using System;
using System.Globalization;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Keeps the configured Major.Minor.Patch release version while generating a
/// unique build number. CI can pin either value for a reproducible build.
/// </summary>
public sealed class ProjectSBuildIdentityProcessor : IPreprocessBuildWithReport
{
    public const string AppVersionEnvironmentVariable = "PROJECTS_APP_VERSION";
    public const string BuildNumberEnvironmentVariable = "PROJECTS_BUILD_NUMBER";
    public const string DeploymentEnvironmentVariable = "PROJECTS_ENVIRONMENT";
    public const string ApplicationIdentityEnvironmentVariable = "PROJECTS_APPLICATION_IDENTITY";
    const string DevelopmentApplicationSuffix = ".dev";
    const string DevelopmentProductSuffix = " Dev";

    static readonly DateTime BuildNumberEpochUtc =
        new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public int callbackOrder => -1000;

    public void OnPreprocessBuild(BuildReport report)
    {
        DateTime utcNow = DateTime.UtcNow;
        string appVersion = ResolveAppVersion(
            Environment.GetEnvironmentVariable(AppVersionEnvironmentVariable),
            PlayerSettings.bundleVersion);
        int buildNumber = ResolveBuildNumber(
            Environment.GetEnvironmentVariable(BuildNumberEnvironmentVariable),
            utcNow);

        ProjectSBackendSettings settings = AssetDatabase.LoadAssetAtPath<ProjectSBackendSettings>(
            "Assets/Resources/ProjectSBackendSettings.asset");
        if (settings == null)
            throw new BuildFailedException("ProjectS backend settings are required for a player build.");

        string deploymentEnvironment = ResolveDeploymentEnvironment(
            Environment.GetEnvironmentVariable(DeploymentEnvironmentVariable),
            settings.MobileBuildEnvironment == ProjectSBackendEnvironment.Live ? "live" : "dev");
        if (!string.Equals(deploymentEnvironment, "dev", StringComparison.Ordinal)
            && !string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal))
        {
            throw new BuildFailedException(
                $"{DeploymentEnvironmentVariable} must be either 'dev' or 'live'.");
        }
        string applicationIdentity = ResolveApplicationIdentity(
            Environment.GetEnvironmentVariable(ApplicationIdentityEnvironmentVariable),
            deploymentEnvironment);
        if (string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal)
            && (report.summary.options & BuildOptions.Development) != 0)
        {
            throw new BuildFailedException(
                "Live backend builds must be release builds. Development builds are restricted to dev.");
        }
        EnsureServerAuthoritativeEconomyReady(deploymentEnvironment);
        if (!settings.IsEnvironmentConfigured(deploymentEnvironment))
        {
            throw new BuildFailedException(
                $"The {deploymentEnvironment} backend profile is incomplete. Configure its region, " +
                "Cognito Identity Pool ID, and HTTPS API endpoint whose stage matches the environment before building.");
        }

        PlayerSettings.bundleVersion = appVersion;
        PlayerSettings.iOS.buildNumber = buildNumber.ToString(CultureInfo.InvariantCulture);
        PlayerSettings.Android.bundleVersionCode = buildNumber;
        ConfigureMobileApplicationIdentity(report.summary.platform, applicationIdentity);
        settings.SetGeneratedBuildIdentity(deploymentEnvironment, buildNumber);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();

        Debug.Log(
            $"[ProjectSBuild] target={report.summary.platform}, " +
                $"version={appVersion}, build={buildNumber}, environment={deploymentEnvironment}");
    }

    public static void ConfigureMobileApplicationIdentity(BuildTarget target, string applicationIdentity)
    {
        if (target != BuildTarget.Android && target != BuildTarget.iOS)
        {
            return;
        }

        NamedBuildTarget namedBuildTarget = target == BuildTarget.Android
            ? NamedBuildTarget.Android
            : NamedBuildTarget.iOS;
        string configuredIdentifier = PlayerSettings.GetApplicationIdentifier(namedBuildTarget)?.Trim();
        if (string.IsNullOrWhiteSpace(configuredIdentifier))
        {
            throw new BuildFailedException(
                $"An application identifier is required for the {target} build target.");
        }

        string baseIdentifier = StripDevelopmentSuffix(configuredIdentifier, DevelopmentApplicationSuffix);
        string applicationIdentifier = string.Equals(applicationIdentity, "dev", StringComparison.Ordinal)
            ? baseIdentifier + DevelopmentApplicationSuffix
            : baseIdentifier;
        PlayerSettings.SetApplicationIdentifier(namedBuildTarget, applicationIdentifier);

        string baseProductName = StripDevelopmentSuffix(PlayerSettings.productName, DevelopmentProductSuffix);
        PlayerSettings.productName = string.Equals(applicationIdentity, "dev", StringComparison.Ordinal)
            ? baseProductName + DevelopmentProductSuffix
            : baseProductName;
    }

    static string ResolveApplicationIdentity(string configuredValue, string deploymentEnvironment)
    {
        string candidate = string.IsNullOrWhiteSpace(configuredValue)
            ? (string.Equals(deploymentEnvironment, "dev", StringComparison.Ordinal) ? "dev" : "production")
            : configuredValue.Trim();
        if (!string.Equals(candidate, "dev", StringComparison.Ordinal)
            && !string.Equals(candidate, "production", StringComparison.Ordinal))
        {
            throw new BuildFailedException(
                $"{ApplicationIdentityEnvironmentVariable} must be either 'dev' or 'production'.");
        }
        if (string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal)
            && !string.Equals(candidate, "production", StringComparison.Ordinal))
        {
            throw new BuildFailedException("Live backend builds must use the production application identity.");
        }

        return candidate;
    }

    static string StripDevelopmentSuffix(string value, string suffix)
    {
        string normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return normalized;
        }

        return normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? normalized.Substring(0, normalized.Length - suffix.Length)
            : normalized;
    }

    public static string ResolveAppVersion(string configuredValue, string currentAppVersion)
    {
        string candidate = string.IsNullOrWhiteSpace(configuredValue)
            ? currentAppVersion?.Trim()
            : configuredValue.Trim();
        if (string.IsNullOrEmpty(candidate)
            || candidate.Split('.').Length != 3
            || !Version.TryParse(candidate, out Version parsed)
            || parsed.Major < 0
            || parsed.Minor < 0
            || parsed.Build < 0)
        {
            throw new BuildFailedException(
                $"{AppVersionEnvironmentVariable} or PlayerSettings.bundleVersion must be a " +
                "three-part numeric Major.Minor.Patch version.");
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

    public static void EnsureServerAuthoritativeEconomyReady(string deploymentEnvironment)
    {
        // /save-all still accepts client-authored currency and rewards in dev.
        // A live build cannot safely save progress until gameplay uses the
        // server-owned command contracts. Fail before mutating build identity.
        if (string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal))
            throw new BuildFailedException(
                "Live build blocked: migrate gameplay writes from /save-all to server-authoritative commands.");
    }
}
