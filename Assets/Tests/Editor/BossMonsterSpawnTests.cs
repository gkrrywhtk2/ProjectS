#if UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class BossMonsterSpawnTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<Object> created = new();

    [TearDown]
    public void TearDown()
    {
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null)
                Object.DestroyImmediate(created[index]);
        created.Clear();
        Time.timeScale = 1f;
    }

    [Test]
    public void EmptyTimedScheduleIsUsableOnlyForTheMatchingRunningBossRun()
    {
        MonsterManager manager = CreateManager(out StageSpawnProfile profile, out BossRunSession session);
        Assert.That(Invoke(manager, "HasUsableSpawnProfile"), Is.True);

        Invoke(session, "SetPhase", BossRunPhase.Preview);
        Assert.That(Invoke(manager, "HasUsableSpawnProfile"), Is.False);
        Invoke(session, "SetPhase", BossRunPhase.Running);

        StageSpawnProfile otherLocalProfile = CreateProfile();
        manager.ApplyStageSpawnProfile(otherLocalProfile);
        Assert.That(Invoke(manager, "HasUsableSpawnProfile"), Is.False);
        manager.ApplyStageSpawnProfile(profile);
        Assert.That(Invoke(manager, "HasUsableSpawnProfile"), Is.True);
    }

    [Test]
    public void StaleTimedEntriesAreBlockedWhileOtherLocalStagesKeepTheirSchedule()
    {
        MonsterManager manager = CreateManager(out StageSpawnProfile profile, out BossRunSession session);
        Set(profile, "timedSpawns", new[] { CreateTimedEntry() });
        manager.ApplyStageSpawnProfile(profile);
        Assert.That(Invoke(manager, "SpawnDueTimedEntries", profile, 0f), Is.Zero);

        StageSpawnProfile otherLocalProfile = CreateProfile();
        Set(otherLocalProfile, "timedSpawns", new[] { CreateTimedEntry() });
        manager.ApplyStageSpawnProfile(otherLocalProfile);
        Assert.That(Invoke(manager, "SpawnDueTimedEntries", otherLocalProfile, 0f), Is.EqualTo(1));
        Assert.That(Invoke(manager, "SpawnDueTimedEntries", otherLocalProfile, 0f), Is.Zero);
    }

    [Test]
    public void EmptyBossScheduleStillClearsAtDurationAfterPauseAndResume()
    {
        MonsterManager manager = CreateManager(out StageSpawnProfile profile, out BossRunSession session);
        GameStateManager state = CreateComponent<GameStateManager>();
        GameTimeManager clock = CreateComponent<GameTimeManager>();
        Set(manager, "gameStateManager", state);
        Set(manager, "gameTimeManager", clock);
        state.SetState(GameState.Playing);
        Set(clock, "elapsedSeconds", 120f);
        IEnumerator timer = (IEnumerator)Invoke(manager, "SpawnTimedLocalBossMonsters", profile);
        Assert.That(timer.MoveNext(), Is.True);

        state.PauseGame();
        Assert.That(timer.MoveNext(), Is.False);
        Assert.That(clock.ElapsedSeconds, Is.EqualTo(120f));
        Assert.That(state.IsClear, Is.False);

        state.ResumeGame();
        timer = (IEnumerator)Invoke(manager, "SpawnTimedLocalBossMonsters", profile);
        Set(clock, "elapsedSeconds", 299f);
        Assert.That(timer.MoveNext(), Is.True);
        Assert.That(state.IsClear, Is.False);
        Set(clock, "elapsedSeconds", 300f);
        Assert.That(timer.MoveNext(), Is.False);
        Assert.That(state.IsClear, Is.True);
    }

    [Test]
    public void FixedBossSpawnsOnceAndManualNormalMonsterSpawnsAreBlocked()
    {
        MonsterManager manager = CreateManager(out StageSpawnProfile profile, out BossRunSession session);
        MonsterSpawner spawner = CreateComponent<MonsterSpawner>();
        Monster_Health template = CreateComponent<Monster_Health>();
        Set(spawner, "monsterPrefab", template.gameObject);
        Set(manager, "monsterSpawner", spawner);
        MonsterData bossData = ScriptableObject.CreateInstance<MonsterData>();
        created.Add(bossData);
        Set(bossData, "baseHealth", 100f);
        Set(session.Content, "bossData", bossData);

        Assert.That(manager.SpawnMonster(bossData, null), Is.Null);
        Invoke(manager, "SpawnFixedScoreBossIfNeeded");
        Invoke(manager, "SpawnFixedScoreBossIfNeeded");
        Assert.That(spawner.transform.childCount, Is.EqualTo(1));
        Assert.That(spawner.transform.GetChild(0).GetComponent<Monster_Health>().IsFixedBoss, Is.True);

        Invoke(session, "SetPhase", BossRunPhase.Finished);
        Assert.That(manager.SpawnMonster(bossData, null), Is.Not.Null);
        Assert.That(spawner.transform.childCount, Is.EqualTo(2));
    }

    [TestCase("OnDisable")]
    [TestCase("OnDestroy")]
    public void BossTimerCleanupSkipsDestroyedHudAndRemainsIdempotent(string lifecycleMethod)
    {
        MonsterManager manager = CreateComponent<MonsterManager>();
        InGameTopSlider hud = CreateComponent<InGameTopSlider>();
        Set(manager, "inGameTopSlider", hud);
        SeedBossTimeLimitState(manager);
        Object.DestroyImmediate(hud.gameObject);

        Assert.That(hud == null, Is.True, "The cached HUD must have Unity's destroyed-object null semantics.");
        Assert.That(ReferenceEquals(hud, null), Is.False, "A managed reference must remain cached.");

        for (int cleanup = 0; cleanup < 2; cleanup++)
        {
            Assert.DoesNotThrow(() => Invoke(manager, lifecycleMethod));
            AssertBossTimeLimitCleared(manager);
        }
    }

    [TestCase("OnDisable")]
    [TestCase("OnDestroy")]
    public void BossTimerCleanupStillHidesLiveHud(string lifecycleMethod)
    {
        MonsterManager manager = CreateComponent<MonsterManager>();
        InGameTopSlider hud = CreateComponent<InGameTopSlider>();
        Set(manager, "inGameTopSlider", hud);
        SeedBossTimeLimitState(manager);
        Set(hud, "bossTimerActive", true);
        Set(hud, "bossTimerRemainingSeconds", 12f);

        for (int cleanup = 0; cleanup < 2; cleanup++)
        {
            Assert.DoesNotThrow(() => Invoke(manager, lifecycleMethod));
            AssertBossTimeLimitCleared(manager);
            Assert.That(Get(hud, "bossTimerActive"), Is.False);
            Assert.That(Get(hud, "bossTimerRemainingSeconds"), Is.EqualTo(0f));
        }
    }

    void SeedBossTimeLimitState(MonsterManager manager)
    {
        HashSet<Monster_Health> tracked = (HashSet<Monster_Health>)Get(manager, "trackedBossHealths");
        tracked.Add(CreateComponent<Monster_Health>());
        Set(manager, "activeBossTimerMonsterCount", 1);
        Set(manager, "activeBossTimeLimitSeconds", 30f);
        Set(manager, "activeBossRemainingSeconds", 12f);
    }

    static void AssertBossTimeLimitCleared(MonsterManager manager)
    {
        Assert.That((HashSet<Monster_Health>)Get(manager, "trackedBossHealths"), Is.Empty);
        Assert.That(Get(manager, "activeBossTimerMonsterCount"), Is.EqualTo(0));
        Assert.That(Get(manager, "activeBossTimeLimitSeconds"), Is.EqualTo(0f));
        Assert.That(Get(manager, "activeBossRemainingSeconds"), Is.EqualTo(0f));
        Assert.That(Get(manager, "bossTimeLimitCoroutine"), Is.Null);
    }

    MonsterManager CreateManager(out StageSpawnProfile profile, out BossRunSession session)
    {
        MonsterManager manager = CreateComponent<MonsterManager>();
        profile = CreateProfile();
        BossContentConfig content = ScriptableObject.CreateInstance<BossContentConfig>();
        created.Add(content);
        Set(content, "combatProfile", profile);
        session = CreateComponent<BossRunSession>();
        Set(session, "content", content);
        Invoke(session, "SetPhase", BossRunPhase.Running);
        Set(manager, "bossRunSession", session);
        manager.ApplyStageSpawnProfile(profile);
        return manager;
    }

    StageSpawnProfile CreateProfile()
    {
        StageSpawnProfile profile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        created.Add(profile);
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 300f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        return profile;
    }

    static StageTimedSpawnEntry CreateTimedEntry()
    {
        StageTimedSpawnEntry entry = new();
        Set(entry, "triggerTimeSeconds", 0f);
        return entry;
    }

    T CreateComponent<T>() where T : Component
    {
        GameObject root = new(typeof(T).Name);
        root.SetActive(false);
        created.Add(root);
        return root.AddComponent<T>();
    }

    static object Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, PrivateInstance);
        Assert.That(method, Is.Not.Null, name);
        return method.Invoke(target, arguments);
    }

    static void Set(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        Assert.That(field, Is.Not.Null, name);
        field.SetValue(target, value);
    }

    static object Get(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, PrivateInstance);
        Assert.That(field, Is.Not.Null, name);
        return field.GetValue(target);
    }
}
#endif
