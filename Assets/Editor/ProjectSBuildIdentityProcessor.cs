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
    const string AndroidProductName = "ShootShootHero";
    const string DevelopmentAndroidPackage = "com.ninedragonsgames.shootshoothero.dev";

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
        bool internalBillingBuild = ProjectSInternalBillingBuild.IsBuilding;
        bool internalGoogleBillingBuild = ProjectSInternalGoogleBillingBuild.IsBuilding;
        if (internalBillingBuild && internalGoogleBillingBuild)
            throw new BuildFailedException("Billing trial build modes cannot be combined.");
        if (internalBillingBuild)
            throw new BuildFailedException("The legacy fixed-identity Android trial is retired; use the Google-account trial for the current live app.");
        else if (internalGoogleBillingBuild)
            ProjectSInternalGoogleBillingBuild.ValidatePreprocess(report, settings, deploymentEnvironment);
        else
        {
            EnsureInternalBillingTestNotPackaged(
                PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android),
                System.IO.File.Exists("Assets/Resources/ProjectSInternalBillingTest.json")
                || AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/ProjectSInternalBillingTest.json") != null);
            bool googleAuthPresent = System.IO.File.Exists("Assets/Resources/ProjectSAndroidGoogleAuth.json")
                || System.IO.Directory.Exists("Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib");
            if (googleAuthPresent && !IsApprovedGoogleAuthBuild(deploymentEnvironment))
                throw new BuildFailedException("Remove Google billing trial resources before a normal build.");
        }
        if (!string.Equals(deploymentEnvironment, "dev", StringComparison.Ordinal)
            && !string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal))
        {
            throw new BuildFailedException(
                $"{DeploymentEnvironmentVariable} must be either 'dev' or 'live'.");
        }
        string applicationIdentity = ResolveApplicationIdentity(
            Environment.GetEnvironmentVariable(ApplicationIdentityEnvironmentVariable),
            deploymentEnvironment);
        if (report.summary.platform == BuildTarget.Android && deploymentEnvironment == "dev"
            && !IsApprovedGoogleAuthBuild(deploymentEnvironment))
            throw new BuildFailedException(
                "DEV Android builds require the configured Google sign-in bridge. Use Tools/GooglePlay/build.sh with the dev or closed-test flavor.");
        if (string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal)
            && (report.summary.options & BuildOptions.Development) != 0)
        {
            throw new BuildFailedException(
                "Live backend builds must be release builds. Development builds are restricted to dev.");
        }
        if (!internalBillingBuild && !internalGoogleBillingBuild) EnsureServerAuthoritativeEconomyReady(deploymentEnvironment);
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
        if (report.summary.platform == BuildTarget.Android || report.summary.platform == BuildTarget.iOS)
        {
            var namedTarget = report.summary.platform == BuildTarget.Android ? NamedBuildTarget.Android : NamedBuildTarget.iOS;
            string profile = Environment.GetEnvironmentVariable("PROJECTS_BUILD_PROFILE");
            if (!string.IsNullOrEmpty(profile) && (!settings.EnableForInternalTesters
                || !settings.BlockGameplayEntryUntilHandshakeForInternalTesters))
                throw new BuildFailedException("A saved mobile profile requires the backend entry gate.");
            ProjectSMobileBuildProfilePolicy.ValidateSelected(profile,
                report.summary.platform, deploymentEnvironment, applicationIdentity, appVersion,
                PlayerSettings.GetApplicationIdentifier(namedTarget), report.summary.options);
        }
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

        string applicationIdentifier = ResolveMobileApplicationIdentifier(target, applicationIdentity, configuredIdentifier);
        PlayerSettings.SetApplicationIdentifier(namedBuildTarget, applicationIdentifier);

        // Unity writes the Android launcher label from this value before Gradle runs.
        string baseProductName = target == BuildTarget.Android
            ? AndroidProductName
            : StripDevelopmentSuffix(PlayerSettings.productName, DevelopmentProductSuffix);
        PlayerSettings.productName = string.Equals(applicationIdentity, "dev", StringComparison.Ordinal)
            ? baseProductName + DevelopmentProductSuffix
            : baseProductName;
    }

    internal static string ResolveMobileApplicationIdentifier(BuildTarget target, string applicationIdentity, string configuredIdentifier)
    {
        if (target == BuildTarget.Android)
            return string.Equals(applicationIdentity, "dev", StringComparison.Ordinal)
                ? DevelopmentAndroidPackage : GoogleLiveBillingTestPolicy.ProductionPackage;
        string baseIdentifier = StripDevelopmentSuffix(configuredIdentifier, DevelopmentApplicationSuffix);
        return string.Equals(applicationIdentity, "dev", StringComparison.Ordinal)
            ? baseIdentifier + DevelopmentApplicationSuffix : baseIdentifier;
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

    // Only the environment/identity pairs deliberately staged by the Play
    // build may include the bridge, with the audience supplied to that build.
    internal static bool IsGoogleAuthFlavorAllowed(string environment, string flavor, string identity)
        => (environment == "live" && flavor == "production-live" && identity == "production")
            || (environment == "dev" && flavor == "dev" && identity == "dev")
            || (environment == "dev" && flavor == "closed-test" && identity == "production");

    static bool IsApprovedGoogleAuthBuild(string deploymentEnvironment)
    {
        if (!IsGoogleAuthFlavorAllowed(deploymentEnvironment,
                Environment.GetEnvironmentVariable("PROJECTS_GOOGLEPLAY_BUILD_FLAVOR"),
                Environment.GetEnvironmentVariable(ApplicationIdentityEnvironmentVariable)))
            return false;
        const string resource = "Assets/Resources/ProjectSAndroidGoogleAuth.json";
        const string plugin = "Assets/Plugins/Android/ProjectSAndroidGoogleAuth.androidlib";
        if (!System.IO.File.Exists(resource) || !System.IO.Directory.Exists(plugin)) return false;
        try
        {
            var config = JsonUtility.FromJson<GoogleAndroidAuthConfiguration>(System.IO.File.ReadAllText(resource));
            return config?.IsValid() == true
                && config.serverClientId == Environment.GetEnvironmentVariable("PROJECTS_GOOGLE_WEB_CLIENT_ID")
                && Array.Exists(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';'),
                    symbol => symbol.Trim() == "PROJECTS_ANDROID_GOOGLE_AUTH");
        }
        catch (Exception) { return false; }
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
        // Launch decision (2026-11-24): LIVE saves progress through the public
        // /save-all like dev. Gold and gems are client-owned; the server only
        // keeps the purchase/refund ledger that guarantees paid gems. A live
        // build is still refused until its endpoint/identity pool are set (see
        // IsEnvironmentConfigured) and until the server's LIVE gates are open.
        if (!string.Equals(deploymentEnvironment, "dev", StringComparison.Ordinal)
            && !string.Equals(deploymentEnvironment, "live", StringComparison.Ordinal))
            throw new BuildFailedException("The deployment environment must be dev or live.");
    }

    public static void EnsureInternalBillingTestNotPackaged(string androidSymbols, bool internalConfigExists)
    {
        // A future restricted test build requires a separately reviewed build
        // path, verified API/IP fence and teardown. A symbol alone must never
        // turn this draft into a distributable build.
        foreach (string symbol in (androidSymbols ?? string.Empty).Split(';'))
            if (symbol.Trim() == "PROJECTS_INTERNAL_BILLING_TEST" || symbol.Trim() == "PROJECTS_INTERNAL_GOOGLE_BILLING_TEST")
                throw new BuildFailedException("Internal billing test builds are not yet approved for distribution.");
        if (internalConfigExists)
            throw new BuildFailedException("Remove the internal billing test configuration before a normal build.");
    }
}
