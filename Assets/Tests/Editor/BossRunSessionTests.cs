#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class BossRunSessionTests
{
    const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    readonly List<UnityEngine.Object> created = new();
    string bestKey;

    [TearDown]
    public void TearDown()
    {
        if (!string.IsNullOrEmpty(bestKey))
            PlayerPrefs.DeleteKey(bestKey);

        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null)
                UnityEngine.Object.DestroyImmediate(created[i]);

        created.Clear();
        Time.timeScale = 1f;
    }

    [Test]
    public void OnlyTheBoundBossScores_AndPauseDoesNotFinishTheRun()
    {
        BossRunSession run = CreateRun(out GameStateManager state);
        Monster_Health boss = CreateMonster(100f, true);
        Monster_Health normalMonster = CreateMonster(100f, false);
        Assert.That(run.TryBindBoss(boss), Is.True);

        Hit(normalMonster, 40);
        Assert.That(run.CurrentScore, Is.Zero);

        Hit(boss, 75);
        Assert.That(run.CurrentScore, Is.EqualTo(75));
        state.PauseGame();
        Assert.That(run.Phase, Is.EqualTo(BossRunPhase.Running));
        state.ResumeGame();

        Hit(boss, 25);
        Assert.That(run.CurrentScore, Is.EqualTo(100));
        Assert.That(boss.IsDead, Is.False);
        Assert.That(boss.CurrentHealth, Is.EqualTo(100f));
        state.ReadyGame();
        Assert.That(run.Phase, Is.EqualTo(BossRunPhase.Running));
    }

    [TestCase(GameState.GameOver)]
    [TestCase(GameState.Clear)]
    public void TerminalStateFinalizesOnce_AndTheNextRunComparesAgainstTheSavedBest(GameState terminalState)
    {
        BossRunSession run = CreateRun(out GameStateManager state);
        Monster_Health boss = CreateMonster(100f, true);
        Assert.That(run.TryBindBoss(boss), Is.True);
        Hit(boss, 180);

        state.SetState(terminalState);
        Assert.That(run.Phase, Is.EqualTo(BossRunPhase.Finished));
        Assert.That(run.CurrentScore, Is.EqualTo(180));
        Assert.That(run.BestScore, Is.Zero); // Only the server acknowledgment changes the cached best.
        run.ObserveServerBest(180);
        Assert.That(run.BestScore, Is.EqualTo(180));
        Assert.That(run.IsNewBest, Is.True);
        Assert.That(run.TryFinishRun(), Is.False);
        Hit(boss, 90);
        Assert.That(run.CurrentScore, Is.EqualTo(180));

        run.ClosePreview();
        run.OpenPreview();
        Authorize(run);
        Assert.That(run.TryBeginRun(), Is.True);
        Assert.That(run.PreviousBestScore, Is.EqualTo(180));
        state.SetState(GameState.Playing);
        Assert.That(run.TryBindBoss(boss), Is.True);
        Hit(boss, 50);
        Assert.That(run.TryFinishRun(), Is.True);
        Assert.That(run.BestScore, Is.EqualTo(180));
        Assert.That(run.IsNewBest, Is.False);
    }

    [Test]
    public void ConfirmedGiveUpFinalizesWhilePaused_WithoutASecondSave()
    {
        BossRunSession run = CreateRun(out GameStateManager state);
        Monster_Health boss = CreateMonster(100f, true);
        Assert.That(run.TryBindBoss(boss), Is.True);
        Hit(boss, 42);
        state.PauseGame();

        Assert.That(run.Phase, Is.EqualTo(BossRunPhase.Running));
        Assert.That(run.TryFinishRun(), Is.True);
        Assert.That(run.TryFinishRun(), Is.False);
        Assert.That(run.BestScore, Is.Zero);
        run.ObserveServerBest(42);
        Assert.That(run.BestScore, Is.EqualTo(42));
        Hit(boss, 100);
        Assert.That(run.CurrentScore, Is.EqualTo(42));
    }

    [Test]
    public void TimedBossHasNoWaveProgress_WhileNormalStagesKeepTheSharedTenSegments()
    {
        GameObject managerObject = new("BossTimedSpawnManager");
        managerObject.SetActive(false);
        created.Add(managerObject);
        MonsterManager manager = managerObject.AddComponent<MonsterManager>();

        StageRuntimeBalanceSettings settings = ScriptableObject.CreateInstance<StageRuntimeBalanceSettings>();
        created.Add(settings);
        Set(settings, "waveSpawnSegmentCount", 10);
        Set(manager, "runtimeBalanceSettings", settings);

        StageSpawnProfile bossProfile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        StageSpawnProfile normalProfile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        created.Add(bossProfile);
        created.Add(normalProfile);
        Set(bossProfile, "localOnlyResult", true);
        Set(bossProfile, "playMode", StagePlayMode.TimedSurvival);
        Set(bossProfile, "targetDurationSeconds", 300f);
        Set(bossProfile, "timedSpawns", new[] {
            CreateTimedEntry(0f), CreateTimedEntry(10f), CreateTimedEntry(290f),
            CreateTimedEntry(300f)
        });
        Set(normalProfile, "waveSpawnSegmentCountOverride", 2);

        manager.ApplyStageSpawnProfile(bossProfile);
        Assert.That(manager.TargetWaveCount, Is.Zero);
        Assert.That(manager.WaveProgress01, Is.Zero);
        Assert.That(bossProfile.TargetDurationSeconds, Is.EqualTo(300f));

        MethodInfo dueSpawns = typeof(MonsterManager).GetMethod(
            "SpawnDueTimedEntries", PrivateInstance);
        Assert.That(dueSpawns, Is.Not.Null);
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 0f }), Is.EqualTo(1));
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 0f }), Is.EqualTo(0));
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 15f }), Is.EqualTo(1));
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 299f }), Is.EqualTo(1));
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 300f }), Is.EqualTo(0));

        manager.ApplyStageSpawnProfile(bossProfile);
        Assert.That(dueSpawns.Invoke(manager, new object[] { bossProfile, 0f }), Is.EqualTo(1));

        MethodInfo resolveCount = typeof(MonsterManager).GetMethod(
            "GetWaveSpawnSegmentCount", PrivateInstance);
        Assert.That(resolveCount, Is.Not.Null);
        Assert.That(resolveCount.Invoke(manager, new object[] { normalProfile }), Is.EqualTo(10));

        MethodInfo burstCount = typeof(MonsterManager).GetMethod(
            "GetWaveTableSegmentSpawnCount", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(burstCount, Is.Not.Null);
        Assert.That(burstCount.Invoke(null, new object[] { 5, 10, 0 }), Is.EqualTo(1));
        Assert.That(burstCount.Invoke(null, new object[] { 5, 10, 9 }), Is.EqualTo(0));
    }

    [Test]
    public void TimedMonsterHealthScalesWithElapsedTime_WithoutChangingStageWaveHealth()
    {
        MonsterData monster = ScriptableObject.CreateInstance<MonsterData>();
        StageSpawnProfile profile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        created.Add(monster);
        created.Add(profile);
        Set(monster, "baseHealth", 100f);
        Set(profile, "timedMonsterHealthIncreasePercentPerMinute", 36f);
        Set(profile, "monsterHealthIncreasePercentPerWave", 12f);

        Assert.That(MonsterHealthResolver.ResolveTimed(monster, profile, 0f, 0f).MaxHealth,
            Is.EqualTo(100f).Within(0.01f));
        Assert.That(MonsterHealthResolver.ResolveTimed(monster, profile, 60f, 0f).MaxHealth,
            Is.EqualTo(136f).Within(0.01f));
        Assert.That(MonsterHealthResolver.ResolveMaxHealth(monster, profile, 5, 0f),
            Is.EqualTo(160f).Within(0.01f));
    }

    BossRunSession CreateRun(out GameStateManager state)
    {
        state = CreateComponent<GameStateManager>();
        StageSpawnProfile profile = ScriptableObject.CreateInstance<StageSpawnProfile>();
        created.Add(profile);
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 300f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        Set(profile, "timedSpawns", new[] { CreateTimedEntry(0f) });

        MonsterData bossData = ScriptableObject.CreateInstance<MonsterData>();
        created.Add(bossData);
        BossContentConfig content = ScriptableObject.CreateInstance<BossContentConfig>();
        created.Add(content);
        string contentId = "test-" + Guid.NewGuid().ToString("N");
        bestKey = "boss.server.best.dev.test-player." + contentId;
        Set(content, "contentId", contentId);
        Set(content, "bossData", bossData);
        Set(content, "combatProfile", profile);
        Set(content, "durationSeconds", 300f);

        BossRunSession run = CreateComponent<BossRunSession>();
        Set(run, "content", content);
        run.ConfigureSeason(contentId, "dev", "test-player");
        run.OpenPreview();
        Authorize(run);
        Assert.That(run.TryBeginRun(), Is.True);
        state.SetState(GameState.Playing);
        return run;
    }

    static void Authorize(BossRunSession run)
    {
        Assert.That(run.AuthorizeRun(new BossRunStartResponse
        {
            seasonId = run.SeasonId, contentId = run.Content.ContentId,
            runId = Guid.NewGuid().ToString("D"), serverNow = 1, endsAt = 1000
        }), Is.True);
    }

    [Test]
    public void ServerCorrectionsCanLowerBest_AndSeasonOrAccountChangesDoNotShareIt()
    {
        BossRunSession run = CreateRun(out _);
        run.TryFinishRun();
        run.ObserveServerBest(200);
        run.ObserveServerBest(50);
        Assert.That(run.BestScore, Is.EqualTo(50));
        string seasonId = run.SeasonId;
        run.ConfigureSeason("next-season", "dev", "test-player");
        Assert.That(run.BestScore, Is.Zero);
        run.ConfigureSeason(seasonId, "live", "test-player");
        Assert.That(run.BestScore, Is.Zero);
        run.ConfigureSeason(seasonId, "dev", "other-player");
        Assert.That(run.BestScore, Is.Zero);
        run.ConfigureSeason(seasonId, "dev", "test-player");
        Assert.That(run.BestScore, Is.EqualTo(50));
    }

    [Test]
    public void ConsumedRunAuthorizationCannotStartAgain()
    {
        BossRunSession run = CreateRun(out _);
        run.TryFinishRun();
        run.OpenPreview();
        Assert.That(run.TryBeginRun(), Is.False);
        Authorize(run);
        Assert.That(run.TryBeginRun(), Is.True);
    }

    [Test]
    public void PreparingSurvivesLobbyClosingAndStartsWithoutNormalSpawnEntries()
    {
        BossRunSession run = CreateRun(out GameStateManager state);
        run.TryFinishRun();
        state.ReadyGame();
        Set(run.Content.CombatProfile, "timedSpawns", Array.Empty<StageTimedSpawnEntry>());
        run.OpenPreview();

        Assert.That(run.TryPrepareRun(), Is.True);
        Assert.That(run.CurrentScore, Is.Zero);
        run.ClosePreview(); // EnterPlayMode disables the lobby controller.
        run.OpenPreview();
        Assert.That(run.Phase, Is.EqualTo(BossRunPhase.Preparing));
        Assert.That(run.TryBeginRun(), Is.False, "Preparation does not authorize combat.");

        Authorize(run);
        Assert.That(run.TryBeginRun(), Is.True);
        Assert.That(state.IsReady, Is.True, "Only the prepared start enters Playing.");
        state.StartPreparedGame();
        Assert.That(state.IsPlaying, Is.True);
    }

    [Test]
    public void BossDamageGrantsFractionalExperienceOnlyDuringActiveCombat()
    {
        HeroInGameLevel level = CreateComponent<HeroInGameLevel>();
        Set(level, "requiredExpByLevel", new[] { 10000f });
        level.ResetRuntimeState();
        level.ConfigureBossProgression(true);
        BossRunSession run = CreateRun(out GameStateManager state);
        Set(run.Content, "experiencePerDamage", 0.25f);
        Monster_Health boss = CreateMonster(100f, true);
        Monster_Health normal = CreateMonster(100f, false);
        run.TryBindBoss(boss);

        Hit(normal, 40);
        HitRaw(boss, 0.25f);
        Assert.That(run.CurrentScore, Is.Zero);
        Assert.That(level.CurrentExp, Is.EqualTo(0.0625f));
        Hit(boss, 20);
        Assert.That(level.CurrentExp, Is.EqualTo(5.0625f));
        Assert.That(run.CurrentScore, Is.EqualTo(20));

        state.PauseGame();
        Hit(boss, 100);
        Assert.That(level.CurrentExp, Is.EqualTo(5.0625f));
        Assert.That(run.CurrentScore, Is.EqualTo(20));
        state.ResumeGame();
        Hit(boss, 4);
        Assert.That(level.CurrentExp, Is.EqualTo(6.0625f));
        run.TryFinishRun();
        Hit(boss, 100);
        Assert.That(level.CurrentExp, Is.EqualTo(6.0625f));
        Assert.That(level.IsBossProgressionEnabled, Is.False);
    }

    [Test]
    public void DamagePartitionAndScoreCapDoNotChangeExperience()
    {
        HeroInGameLevel level = CreateComponent<HeroInGameLevel>();
        Set(level, "requiredExpByLevel", new[] { float.MaxValue });
        level.ResetRuntimeState();
        level.ConfigureBossProgression(true);
        BossRunSession run = CreateRun(out _);
        Set(run.Content, "experiencePerDamage", 0.125f);
        Monster_Health boss = CreateMonster(100f, true);
        run.TryBindBoss(boss);
        for (int index = 0; index < 8; index++)
            HitRaw(boss, 0.125f);
        Assert.That(level.CurrentExp, Is.EqualTo(0.125f));
        Assert.That(run.CurrentScore, Is.EqualTo(1));

        Set(run, "totalBossDamage", 999_999_999_999d);
        Hit(boss, 8);
        float before = level.CurrentExp;
        Hit(boss, 8);
        Assert.That(run.CurrentScore, Is.EqualTo(999_999_999_999L));
        Assert.That(level.CurrentExp - before, Is.EqualTo(1f));
    }

    Monster_Health CreateMonster(float health, bool fixedBoss)
    {
        Monster_Health monster = CreateComponent<Monster_Health>();
        monster.Initialize(null, health);
        monster.SetFixedBoss(fixedBoss);
        return monster;
    }

    static void Hit(Monster_Health monster, int damage)
    {
        monster.TakeDamage(new DamageContext(
            0, null, damage, damage, damage, false, false, 0f, 1f, true));
    }

    static void HitRaw(Monster_Health monster, float damage)
    {
        typeof(Monster_Health).GetMethod("ApplyDamage", PrivateInstance)
            .Invoke(monster, new object[] { damage, false });
    }

    static StageTimedSpawnEntry CreateTimedEntry(float timeSeconds)
    {
        StageTimedSpawnEntry entry = new();
        Set(entry, "triggerTimeSeconds", timeSeconds);
        return entry;
    }

    T CreateComponent<T>() where T : Component
    {
        GameObject objectToCreate = new(typeof(T).Name);
        created.Add(objectToCreate);
        return objectToCreate.AddComponent<T>();
    }

    static void Set(object target, string field, object value)
    {
        FieldInfo info = target.GetType().GetField(field, PrivateInstance);
        Assert.That(info, Is.Not.Null, field);
        info.SetValue(target, value);
    }
}
#endif
