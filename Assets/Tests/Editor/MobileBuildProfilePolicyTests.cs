#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

public sealed class MobileBuildProfilePolicyTests
{
    static ProjectSMobileBuildProfilePolicy.Profile AndroidDev() => new()
    {
        id = "android-dev", platform = "android", environment = "dev", applicationIdentity = "dev",
        applicationId = "com.ninedragonsgames.shootshoothero.dev", version = "0.1.0",
        distribution = "google-play", flavor = "dev", adMode = "test", backendEnabled = true
    };

    [Test]
    public void AndroidDevRejectsLiveEnvironmentAndDevelopmentBuild()
    {
        var p = AndroidDev();
        Assert.DoesNotThrow(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.Android,
            "dev", "dev", p.version, p.applicationId, BuildOptions.None));
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.Android,
            "live", "dev", p.version, p.applicationId, BuildOptions.None));
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.Android,
            "dev", "dev", p.version, p.applicationId, BuildOptions.Development));
    }

    [Test]
    public void AndroidLiveRequiresProductionPackageAndProductionAds()
    {
        var p = new ProjectSMobileBuildProfilePolicy.Profile
        {
            id = "android-live", platform = "android", environment = "live", applicationIdentity = "production",
            applicationId = "com.komopirates.shootshoothero", version = "1.0.9", distribution = "google-play",
            flavor = "production-live", adMode = "production", backendEnabled = true
        };
        Assert.DoesNotThrow(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.Android,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
        p.adMode = "test";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.Android,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
    }

    [Test]
    public void IosDevRequiresDevelopmentIdentityBackendAndTestAds()
    {
        var p = new ProjectSMobileBuildProfilePolicy.Profile
        {
            id = "ios-dev", platform = "ios", environment = "dev", applicationIdentity = "dev",
            applicationId = "com.ninedragonsgames.shootshoothero.dev", version = "0.1.0",
            distribution = "testflight-internal-only", flavor = "dev-internal", adMode = "test",
            backendEnabled = true, developmentBuild = true
        };
        Assert.DoesNotThrow(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "dev", "dev", p.version, p.applicationId, BuildOptions.Development));
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "dev", p.version, p.applicationId, BuildOptions.Development));
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "dev", "dev", p.version, p.applicationId, BuildOptions.None));
        p.adMode = "production";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "dev", "dev", p.version, p.applicationId, BuildOptions.Development));
    }

    [Test]
    public void IosLiveRequiresProductionIdentityAndProductionAds()
    {
        var p = new ProjectSMobileBuildProfilePolicy.Profile
        {
            id = "ios-live", platform = "ios", environment = "live", applicationIdentity = "production",
            applicationId = "com.komopirates.shootshoothero", version = "1.0.9", distribution = "app-store",
            flavor = "app-store", adMode = "production", backendEnabled = true
        };
        Assert.DoesNotThrow(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
        p.applicationId = "com.komopirates.shootshoothero.dev";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
        p.applicationId = "com.example.otherproduction";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
        p.applicationId = "com.komopirates.shootshoothero";
        p.distribution = "testflight-internal-only";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
    }

    [Test]
    public void OfficialTestFlightUsesLiveBackendButCannotBeAnAppStoreBuild()
    {
        var p = new ProjectSMobileBuildProfilePolicy.Profile
        {
            id = "ios-live-testflight", platform = "ios", environment = "live", applicationIdentity = "production",
            applicationId = "com.komopirates.shootshoothero", version = "1.0.9",
            distribution = "testflight-internal-only", flavor = "live-internal", adMode = "test", backendEnabled = true
        };
        Assert.DoesNotThrow(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
        p.distribution = "app-store";
        Assert.Throws<BuildFailedException>(() => ProjectSMobileBuildProfilePolicy.Validate(p, BuildTarget.iOS,
            "live", "production", p.version, p.applicationId, BuildOptions.None));
    }

#if UNITY_IOS
    [Test]
    public void OfficialIosDisplayNameIsSetWithoutChangingTheDevApp()
    {
        string directory = Path.Combine(Path.GetTempPath(), "projects-ios-name-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "Info.plist");
        try
        {
            var source = new UnityEditor.iOS.Xcode.PlistDocument();
            source.root.SetString("CFBundleDisplayName", "Existing Dev Name");
            source.root.SetString("UnrelatedSetting", "kept");
            source.WriteToFile(path);
            ProjectSAppleIosCapability.SetOfficialDisplayName(directory, "com.ninedragonsgames.shootshoothero.dev");
            var dev = new UnityEditor.iOS.Xcode.PlistDocument(); dev.ReadFromFile(path);
            Assert.That(dev.root["CFBundleDisplayName"].AsString(), Is.EqualTo("Existing Dev Name"));
            ProjectSAppleIosCapability.SetOfficialDisplayName(directory, "com.komopirates.shootshoothero");
            var live = new UnityEditor.iOS.Xcode.PlistDocument(); live.ReadFromFile(path);
            Assert.That(live.root["CFBundleDisplayName"].AsString(), Is.EqualTo("ShootShootHero"));
            Assert.That(live.root["UnrelatedSetting"].AsString(), Is.EqualTo("kept"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void AppleCapabilityRequiresTheMatchingEnvironmentAndBundle()
    {
        const string live = "com.komopirates.shootshoothero";
        const string dev = "com.ninedragonsgames.shootshoothero.dev";
        Assert.That(ProjectSAppleIosCapability.ShouldAddAppleCapability(
            "live", ProjectSBackendEnvironment.Development, live), Is.True);
        Assert.That(ProjectSAppleIosCapability.ShouldAddAppleCapability(
            "dev", ProjectSBackendEnvironment.Live, dev), Is.True);
        Assert.That(ProjectSAppleIosCapability.ShouldAddAppleCapability(
            "live", ProjectSBackendEnvironment.Live, dev), Is.False);
        Assert.That(ProjectSAppleIosCapability.ShouldAddAppleCapability(
            "dev", ProjectSBackendEnvironment.Development, live), Is.False);
    }
#endif
}
#endif
