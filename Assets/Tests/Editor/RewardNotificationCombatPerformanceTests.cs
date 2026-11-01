#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class RewardNotificationCombatPerformanceTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<GameObject> owned = new();
    object previousSession, previousProfile, previousLoading;
    static readonly FieldInfo ProfileCache = typeof(PlayerContentGate).GetField("cachedProfile", Static);
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
    static object Get(object owner, string field) => owner.GetType().GetField(field, Hidden).GetValue(owner);
    static void Call(object owner, string method) => owner.GetType().GetMethod(method, Hidden).Invoke(owner, null);
    [SetUp] public void SetUp()
    {
        var session = typeof(BackendSession).GetField("state", Static);
        previousSession = session.GetValue(null); session.SetValue(null, BackendSessionState.Bypassed);
        previousProfile = ProfileCache.GetValue(null); ProfileCache.SetValue(null, null);
        var loading = typeof(StageEntryLoading).GetField("current", Static);
        previousLoading = loading.GetValue(null); loading.SetValue(null, null);
    }
    [TearDown] public void Cleanup()
    {
        foreach (var go in owned) if (go != null) Object.DestroyImmediate(go);
        typeof(BackendSession).GetField("state", Static).SetValue(null, previousSession);
        ProfileCache.SetValue(null, previousProfile);
        typeof(StageEntryLoading).GetField("current", Static).SetValue(null, previousLoading);
    }
    T Component<T>() where T : Component
    {
        var go = new GameObject(typeof(T).Name, typeof(RectTransform)); go.SetActive(false); owned.Add(go); return go.AddComponent<T>();
    }
    RewardNotificationService Service(GameState state)
    {
        var game = Component<GameStateManager>(); Set(game, "currentState", state);
        var service = Component<RewardNotificationService>(); Set(service, "gameState", game); Set(service, "installed", true); Set(service, "dirty", true);
        return service;
    }
    [TestCase(GameState.Playing)] [TestCase(GameState.Paused)] [TestCase(GameState.Clear)] [TestCase(GameState.GameOver)]
    public void CombatDefersLobbyWorkAndFlushesOnceOnReturn(GameState state)
    {
        var service = Service(state); int refreshes = 0; service.Changed += () => refreshes++;
        for (int i = 0; i < 120; i++) { Call(service, "Update"); Call(service, "LateUpdate"); }
        Assert.That(refreshes, Is.Zero); Assert.That(Get(service, "dirty"), Is.True);
        Assert.That(Get(service, "nextTick"), Is.EqualTo(0d), "The lobby refresh deadline must not be consumed during combat.");
        var game = (GameStateManager)Get(service, "gameState"); Set(game, "currentState", GameState.Ready);
        Call(service, "LateUpdate"); Call(service, "LateUpdate");
        Assert.That(refreshes, Is.EqualTo(1)); Assert.That(Get(service, "dirty"), Is.False);
    }
    [Test] public void EntryOverlayDefersLobbyWorkEvenWhileTheGameIsReady()
    {
        var service = Service(GameState.Ready); int refreshes = 0; service.Changed += () => refreshes++;
        var loading = Component<StageEntryLoading>(); loading.gameObject.SetActive(true);
        typeof(StageEntryLoading).GetField("current", Static).SetValue(null, loading); Set(loading, "closed", false);
        Call(service, "Update"); Call(service, "LateUpdate"); Assert.That(refreshes, Is.Zero);
        loading.Cancel(); Call(service, "LateUpdate"); Assert.That(refreshes, Is.EqualTo(1));
    }
    [Test] public void CachedOwnerStillReadsAccountChangesAndRebindsAfterDestruction()
    {
        var profile = Component<UserProfileManager>();
        Set(profile, "cachedData", new UserProfileData { level = 1 }); Set(profile, "isLoaded", true);
        ProfileCache.SetValue(null, profile);
        Assert.That(PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss), Is.False);
        Set(profile, "cachedData", new UserProfileData { level = 5 });
        Assert.That(PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss), Is.True, "Caching an owner must not cache the account level.");
        Object.DestroyImmediate(profile.gameObject);
        var read = (Func<UserProfileManager>)Delegate.CreateDelegate(typeof(Func<UserProfileManager>), typeof(PlayerContentGate).GetProperty("Profile", Static).GetGetMethod(true));
        Assert.DoesNotThrow(() => read());
        Assert.That(ProfileCache.GetValue(null), Is.Not.SameAs(profile));
    }
    [Test] public void RecordNinetySceneLookupsComparedWithCachedOwner()
    {
        Scene scene = SceneManager.GetSceneByPath(ProjectSStageEntryLoadingInstaller.ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ProjectSStageEntryLoadingInstaller.ScenePath, OpenSceneMode.Additive);
        try
        {
        var read = (Func<UserProfileManager>)Delegate.CreateDelegate(typeof(Func<UserProfileManager>), typeof(PlayerContentGate).GetProperty("Profile", Static).GetGetMethod(true));
        // Read the loaded Main scene's owner without loading, projecting, or saving account data.
        UserProfileManager expected = Object.FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (expected == null) expected = Component<UserProfileManager>();
        ProfileCache.SetValue(null, expected); Assert.That(read(), Is.SameAs(expected));
        double[] search = new double[5], cached = new double[5];
        for (int sample = 0; sample < 5; sample++)
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 90; i++) Object.FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
            watch.Stop(); search[sample] = watch.Elapsed.TotalMilliseconds;
            watch.Restart(); for (int i = 0; i < 90; i++) read(); watch.Stop(); cached[sample] = watch.Elapsed.TotalMilliseconds;
        }
        Directory.CreateDirectory("Library/StageEntryInvestigation");
        File.WriteAllText("Library/StageEntryInvestigation/owner-lookup-benchmark.json", JsonUtility.ToJson(new LookupResult {
            lookups = 90, loadedMonoBehaviours = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            sceneSearchMilliseconds = search, cachedOwnerMilliseconds = cached
        }, true));
        Assert.That(read(), Is.SameAs(expected));
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
    [Serializable] sealed class LookupResult { public int lookups, loadedMonoBehaviours; public double[] sceneSearchMilliseconds, cachedOwnerMilliseconds; }
}
#endif
