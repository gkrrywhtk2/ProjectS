#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

public sealed class BackendStartupGateTests
{
    [TestCase(false, false, false, false, false)]
    [TestCase(true, false, false, false, false)] // Automatic/legacy guest resume must not cancel deletion.
    [TestCase(true, true, false, false, true)]
    [TestCase(true, true, true, false, false)]
    [TestCase(true, true, false, true, false)]
    public void GuestWithdrawalCancellation_RequiresExplicitGuestChoiceWithoutProvider(
        bool chosen, bool explicitChoice, bool apple, bool google, bool expected)
    {
        var method = typeof(BackendStartupGate).GetMethod("ShouldOpenGuestSession", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(method, Is.Not.Null);
        Assert.That(method.Invoke(null, new object[] { chosen, explicitChoice, apple, google }), Is.EqualTo(expected));
    }

    [Test]
    public void GeneratedBuildIdentity_PreservesReleaseVersionAndGeneratesIncreasingBuilds()
    {
        DateTime timestamp = new(2026, 9, 28, 1, 2, 3, DateTimeKind.Utc);

        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveAppVersion(null, "0.1.0"),
            Is.EqualTo("0.1.0"));
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveBuildNumber(null, timestamp),
            Is.GreaterThan(1));
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveBuildNumber(null, timestamp.AddSeconds(1)),
            Is.EqualTo(ProjectSBuildIdentityProcessor.ResolveBuildNumber(null, timestamp) + 1));
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveDeploymentEnvironment("staging-2", "dev"),
            Is.EqualTo("staging-2"));
    }

    [TestCase(null, "0.1.0", "0.1.0")]
    [TestCase("", "1.2.3", "1.2.3")]
    [TestCase("  ", " 2.0.4 ", "2.0.4")]
    [TestCase(" 1.3.2 ", "0.1.0", "1.3.2")]
    [TestCase("1.0.0", null, "1.0.0")]
    public void ReleaseVersion_UsesCiOverrideOrConfiguredPlayerVersion(
        string configuredValue,
        string currentAppVersion,
        string expectedVersion)
    {
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveAppVersion(configuredValue, currentAppVersion),
            Is.EqualTo(expectedVersion));
    }

    [TestCase(null, null)]
    [TestCase(null, "")]
    [TestCase(null, "1.0")]
    [TestCase(null, "1.0.0.1")]
    [TestCase("invalid", "0.1.0")]
    [TestCase("1.0", "0.1.0")]
    [TestCase("1.0.0.1", "0.1.0")]
    [TestCase("1.0.0-dev", "0.1.0")]
    [TestCase("1.-1.0", "0.1.0")]
    public void ReleaseVersion_RejectsMalformedOverrideOrFallback(
        string configuredValue,
        string currentAppVersion)
    {
        Assert.Throws<BuildFailedException>(() =>
            ProjectSBuildIdentityProcessor.ResolveAppVersion(configuredValue, currentAppVersion));
    }

    [Test]
    public void EntryGatePolicy_ProductionAlwaysRequiresHandshake()
    {
        bool requiresHandshake = BackendEntryGatePolicy.RequiresSuccessfulHandshake(
            isEditorOrDevelopmentBuild: false,
            internalTesterEnabled: false,
            blockGameplayEntryForInternalTesters: false);

        Assert.That(requiresHandshake, Is.True);
    }

    [Test]
    public void LiveBuild_IsAllowedToUseClientOwnedSnapshotsOnceItsBackendIsConfigured()
    {
        Assert.DoesNotThrow(() => ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("dev"));
        Assert.DoesNotThrow(() => ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("live"));
        Assert.Throws<BuildFailedException>(() =>
            ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("staging"));
    }

    [Test]
    public void EntryGatePolicy_DevelopmentRequiresBothInternalFlags()
    {
        Assert.That(
            BackendEntryGatePolicy.RequiresSuccessfulHandshake(true, false, true),
            Is.False);
        Assert.That(
            BackendEntryGatePolicy.RequiresSuccessfulHandshake(true, true, false),
            Is.False);
        Assert.That(
            BackendEntryGatePolicy.RequiresSuccessfulHandshake(true, true, true),
            Is.True);
    }

    [Test]
    public void BuildSettings_StartWithBackendStartupBeforeMain()
    {
        EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;

        Assert.That(scenes, Is.Not.Empty);
        Assert.That(scenes[0].enabled, Is.True);
        Assert.That(scenes[0].path, Is.EqualTo("Assets/Scenes/BackendStartup.unity"));
        Assert.That(
            Array.Exists(scenes, scene => scene.enabled && scene.path == "Assets/Scenes/Main.unity"),
            Is.True);
    }

    [Test]
    public void BackendStartupScene_ExistsAndHasExpectedName()
    {
        SceneAsset sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(
            "Assets/Scenes/BackendStartup.unity");

        Assert.That(sceneAsset, Is.Not.Null);
        Assert.That(sceneAsset.name, Is.EqualTo(BackendStartupGate.StartupSceneName));
    }
}
#endif
