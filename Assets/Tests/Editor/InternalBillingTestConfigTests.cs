#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using System;
using System.IO;
using System.IO.Compression;
using UnityEditor.Build;

public sealed class InternalBillingTestConfigTests
{
    const string Region = "ap-northeast-2";
    const string Pool = "ap-northeast-2:11111111-1111-4111-8111-111111111111";
    const string Identity = "ap-northeast-2:22222222-2222-4222-8222-222222222222";
    const string Package = "com.ninedragonsgames.shootshoothero";
    static ProjectSInternalBillingTestConfig Config() => new()
    { environment = "live", packageName = Package, identityPoolId = Pool, identityId = Identity };

    [Test] public void OnlyExactLivePoolAndProductionPackageAreAccepted()
    {
        Assert.That(ProjectSInternalBillingTestConfig.Validate(Config(), "live", Package, Pool, Region), Is.EqualTo(Identity));
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.Validate(Config(), "dev", Package, Pool, Region));
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.Validate(Config(), "live", Package + ".dev", Pool, Region));
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.Validate(Config(), "live", Package, Identity, Region));
        var bad = Config(); bad.identityId = "us-east-1:22222222-2222-4222-8222-222222222222";
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.Validate(bad, "live", Package, Pool, Region));
    }

    [Test] public void ReplacedOrMissingCredentialIdentityFailsClosed()
    {
        ProjectSInternalBillingTestConfig.ValidateReturnedIdentity(Identity, Identity);
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.ValidateReturnedIdentity(Identity, Pool));
        Assert.Throws<InvalidOperationException>(() => ProjectSInternalBillingTestConfig.ValidateReturnedIdentity(Identity, null));
    }

    [Test] public void DraftTestSymbolOrConfigNeverEnablesAnyNormalBuild()
    {
        ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged("SOME_OTHER_DEFINE", false);
        Assert.Throws<BuildFailedException>(() => ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            "SOME_OTHER_DEFINE;PROJECTS_INTERNAL_BILLING_TEST", false));
        Assert.Throws<BuildFailedException>(() => ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged(
            "PROJECTS_INTERNAL_GOOGLE_BILLING_TEST", false));
        Assert.Throws<BuildFailedException>(() => ProjectSBuildIdentityProcessor.EnsureInternalBillingTestNotPackaged("", true));
        Assert.Throws<BuildFailedException>(() => ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("live"));
    }

    [Test] public void TrialBuildOnlyAcceptsAnIsolatedProjectAndNewSiblingOutput()
    {
        string root = "/private/tmp/projects-internal-billing-" + Guid.NewGuid().ToString("N");
        string project = Path.Combine(root, "ProjectS");
        string outputDirectory = Path.Combine(root, "output");
        string identity = Path.Combine(root, "identity.json");
        string output = Path.Combine(outputDirectory, "test.aab");
        try
        {
            Directory.CreateDirectory(project);
            Directory.CreateDirectory(outputDirectory);
            File.WriteAllText(identity, "{}");
            ProjectSInternalBillingBuild.ValidatePaths(project, root, identity, output);
            Assert.Throws<BuildFailedException>(() => ProjectSInternalBillingBuild.ValidatePaths(
                "/Users/example/ProjectS", root, identity, output));
            Assert.Throws<BuildFailedException>(() => ProjectSInternalBillingBuild.ValidatePaths(
                project, root, identity, Path.Combine(project, "test.aab")));
            File.WriteAllText(output, "existing");
            Assert.Throws<BuildFailedException>(() => ProjectSInternalBillingBuild.ValidatePaths(project, root, identity, output));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test] public void GoogleTrialHasItsOwnIsolatedWorkspaceAndCannotOverwriteAnOutput()
    {
        string root = "/private/tmp/projects-internal-google-billing-" + Guid.NewGuid().ToString("N");
        string project = Path.Combine(root, "ProjectS"), outputDirectory = Path.Combine(root, "output");
        string config = Path.Combine(root, "oauth.json"), output = Path.Combine(outputDirectory, "test.aab");
        try
        {
            Directory.CreateDirectory(project); Directory.CreateDirectory(outputDirectory); File.WriteAllText(config, "{}");
            ProjectSInternalGoogleBillingBuild.ValidatePaths(project, root, config, output);
            Assert.Throws<BuildFailedException>(() => ProjectSInternalGoogleBillingBuild.ValidatePaths(
                "/Users/example/ProjectS", root, config, output));
            Assert.Throws<BuildFailedException>(() => ProjectSInternalGoogleBillingBuild.ValidatePaths(
                project, root, config, Path.Combine(project, "test.aab")));
            File.WriteAllText(output, "existing");
            Assert.Throws<BuildFailedException>(() => ProjectSInternalGoogleBillingBuild.ValidatePaths(project, root, config, output));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Test] public void GoogleBundleRejectsFixedIdentityResourcesAndRequiresItsOauthAudience()
    {
        string path = Path.Combine(Path.GetTempPath(), "projects-google-bundle-" + Guid.NewGuid().ToString("N") + ".aab");
        void WriteBundle(string content)
        {
            if (File.Exists(path)) File.Delete(path);
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            using var stream = new StreamWriter(archive.CreateEntry("base/assets/bin/Data/example").Open());
            stream.Write(content);
        }
        try
        {
            WriteBundle("ProjectSAndroidGoogleAuth 12345-abc.apps.googleusercontent.com");
            ProjectSInternalGoogleBillingBuild.VerifyBundleResources(path, "12345-abc.apps.googleusercontent.com");
            Assert.Throws<InvalidDataException>(() => ProjectSInternalGoogleBillingBuild.VerifyBundleResources(path, "other"));
            WriteBundle("ProjectSAndroidGoogleAuth 12345-abc.apps.googleusercontent.com ProjectSInternalBillingTestConfig\0");
            ProjectSInternalGoogleBillingBuild.VerifyBundleResources(path, "12345-abc.apps.googleusercontent.com");
            WriteBundle("ProjectSAndroidGoogleAuth 12345-abc.apps.googleusercontent.com ProjectSInternalBillingTest\0");
            Assert.Throws<InvalidDataException>(() => ProjectSInternalGoogleBillingBuild.VerifyBundleResources(path, "12345-abc.apps.googleusercontent.com"));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
#endif
