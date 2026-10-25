#if UNITY_INCLUDE_TESTS
using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

public sealed class BackendStartupGateTests
{
    [Test]
    public void GeneratedBuildIdentity_IsDeterministicAndStoreSafe()
    {
        DateTime timestamp = new(2026, 9, 28, 1, 2, 3, DateTimeKind.Utc);

        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveAppVersion(null, timestamp),
            Is.EqualTo("2026.9.28"));
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveBuildNumber(null, timestamp),
            Is.GreaterThan(1));
        Assert.That(
            ProjectSBuildIdentityProcessor.ResolveDeploymentEnvironment("staging-2", "dev"),
            Is.EqualTo("staging-2"));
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
    public void LiveBuild_FailsWhileGameplayStillUsesClientSnapshots()
    {
        Assert.DoesNotThrow(() => ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("dev"));
        Assert.Throws<BuildFailedException>(() =>
            ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("live"));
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
