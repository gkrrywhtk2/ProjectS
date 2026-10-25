#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class BossRecordLoadoutTests
{
    const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    readonly List<UnityEngine.Object> created = new();
    readonly List<string> preferenceKeys = new();

    [TearDown]
    public void TearDown()
    {
        foreach (string key in preferenceKeys) PlayerPrefs.DeleteKey(key);
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
        preferenceKeys.Clear();
        Time.timeScale = 1f;
    }

    [Test]
    public void FinishCapturesActualActiveSkillsIncludingZeroDamageAndZeroUpgradeSkills()
    {
        BossRunSession run = CreateRun(out _, out _, out _, out _);
        BossRecordLoadout observedAtFinish = null;
        run.PhaseChanged += phase => { if (phase == BossRunPhase.Finished) observedAtFinish = run.FinishedLoadout; };

        Assert.That(run.TryFinishRun(), Is.True);

        Assert.That(observedAtFinish, Is.Not.Null, "The score queue must see a complete snapshot in the Finished callback.");
        Assert.That(observedAtFinish.schemaVersion, Is.EqualTo(1));
        Assert.That(observedAtFinish.heroId, Is.EqualTo("hero-test"));
        Assert.That(observedAtFinish.heroLevel, Is.EqualTo(7));
        Assert.That(observedAtFinish.skills.Select(skill => skill.skillId), Is.EqualTo(new[] { 0, 2 }));
        Assert.That(observedAtFinish.skills.Select(skill => skill.level), Is.EqualTo(new[] { 0, 2 }),
            "Acquisition is Lv.0; levels count acquired trait nodes, not a trait's greatest node level.");
    }

    [Test]
    public void HeroIdentityAndPermanentLevelAreFrozenAtRunStart()
    {
        BossRunSession run = CreateRun(out HeroManager hero, out HeroProgressManager progress, out _, out _);
        progress.GetProgress(hero.HeroDataSO, "hero-test").level = 99;
        HeroData other = Track(ScriptableObject.CreateInstance<HeroData>());
        Set(other, "heroId", "other-hero");
        Set(hero, "heroDataSO", new[] { other });

        run.TryFinishRun();

        Assert.That(run.FinishedLoadout.heroId, Is.EqualTo("hero-test"));
        Assert.That(run.FinishedLoadout.heroLevel, Is.EqualTo(7));
    }

    [Test]
    public void FinishCancelsAnUnconfirmedChoiceBeforePublishingTheRecordedBuild()
    {
        BossRunSession run = CreateRun(out _, out _, out _, out _);
        HeroInGameLevel level = Create<HeroInGameLevel>();
        ChoiceSkillManager choice = Create<ChoiceSkillManager>();
        Set(run, "heroLevel", level);
        Set(level, "bossProgressionEnabled", true);
        Set(level, "bossChoiceOwner", choice);
        Set(choice, "choiceEventOpen", true);
        SkillChoiceResolution resolution = SkillChoiceResolution.Applied;
        choice.ChoiceEventResolved += value => resolution = value;
        bool openAtFinish = true;
        run.PhaseChanged += phase => { if (phase == BossRunPhase.Finished) openAtFinish = choice.IsChoiceEventOpen; };

        Assert.That(run.TryFinishRun(), Is.True);

        Assert.That(resolution, Is.EqualTo(SkillChoiceResolution.Canceled));
        Assert.That(openAtFinish, Is.False);
        Assert.That(run.FinishedLoadout.skills.Select(skill => skill.level), Is.EqualTo(new[] { 0, 2 }));
    }

    [Test]
    public void MissingActiveSkillsPreserveScoreOnlySubmissionInsteadOfSendingAnInvalidEmptyBuild()
    {
        BossRunSession run = CreateRun(out _, out _, out SkillManager skills, out _);
        foreach (SkillManager.RuntimeSkillSlot slot in skills.RuntimeSkillSlots) slot.SetState(false, false);
        run.TryFinishRun();

        Assert.That(run.FinishedLoadout, Is.Null);
        Assert.That(JsonUtility.ToJson(Request("season-01", run.RunId, 123,
            Guid.NewGuid().ToString("D"), run.FinishedLoadout)), Does.Not.Contain("recordLoadout"));
    }

    [Test]
    public void RuntimeResetAndConsumersCannotMutateFinishedSnapshotOrQueuedPayload()
    {
        BossRunSession run = CreateRun(out _, out _, out SkillManager skills, out SkillTraitUpgradeManager traits);
        run.TryFinishRun();
        BossRankingClient client = Create<BossRankingClient>();
        client.Initialize(run);
        string owner = "dev." + Guid.NewGuid().ToString("D");
        Set(client, "runOwnerIdentity", owner);
        string key = QueueKey(owner);
        Invoke(client, "EnqueueFinishedScore", key);
        string persisted = PlayerPrefs.GetString(key);
        Assert.That(persisted, Does.Contain("recordLoadout"));

        BossRecordLoadout copy = run.FinishedLoadout;
        copy.heroId = "tampered";
        copy.skills[0].skillId = 999;
        copy.skills[1].level = 999;
        Assert.That(run.FinishedLoadout.heroId, Is.EqualTo("hero-test"));
        Assert.That(run.FinishedLoadout.skills[0].skillId, Is.Zero);
        Assert.That(run.FinishedLoadout.skills[1].level, Is.EqualTo(2));
        traits.ResetRuntimeState();
        foreach (SkillManager.RuntimeSkillSlot slot in skills.RuntimeSkillSlots) slot.SetState(false, false);
        run.ResetToIdle();

        Assert.That(PlayerPrefs.GetString(key), Is.EqualTo(persisted));
        object queue = InvokeStatic(typeof(BossRankingClient), "ReadQueue", key);
        object pending = ((System.Collections.IList)GetPublic(queue, "items"))[0];
        BossRecordLoadout queued = (BossRecordLoadout)GetPublic(pending, "recordLoadout");
        Assert.That(GetPublic(pending, "hasRecordLoadout"), Is.True);
        Assert.That(queued.heroId, Is.EqualTo("hero-test"));
        Assert.That(queued.skills[1].level, Is.EqualTo(2));
        Assert.That(run.FinishedLoadout, Is.Null);
    }

    [Test]
    public void DurableQueueKeepsOriginalRequestAndPayloadAcrossReentryAndAccountChanges()
    {
        BossRunSession run = CreateRun(out _, out _, out _, out _);
        run.TryFinishRun();
        BossRankingClient client = Create<BossRankingClient>();
        client.Initialize(run);
        string firstOwner = "dev." + Guid.NewGuid().ToString("D");
        string secondOwner = "dev." + Guid.NewGuid().ToString("D");
        string firstKey = QueueKey(firstOwner), secondKey = QueueKey(secondOwner);
        Set(client, "runOwnerIdentity", firstOwner);
        Invoke(client, "EnqueueFinishedScore", firstKey);
        string persisted = PlayerPrefs.GetString(firstKey);
        Set(run, "finishedLoadout", new BossRecordLoadout { heroId = "later-state", heroLevel = 1, skills = Array.Empty<BossRecordSkill>() });
        Invoke(client, "EnqueueFinishedScore", firstKey);
        Assert.That(PlayerPrefs.GetString(firstKey), Is.EqualTo(persisted), "An existing run keeps its initial request ID and body.");
        Assert.That(PlayerPrefs.HasKey(secondKey), Is.False);
        Set(client, "runOwnerIdentity", secondOwner);
        SetAuto(run, "RunId", Guid.NewGuid().ToString("D"));
        Invoke(client, "EnqueueFinishedScore", secondKey);

        Assert.That(PlayerPrefs.GetString(firstKey), Is.EqualTo(persisted));
        Assert.That(PlayerPrefs.GetString(secondKey), Does.Contain("later-state"));
    }

    [Test]
    public void LegacyQueuedRequestAndNullOverloadPreserveTheExactOriginalFourFieldBody()
    {
        string requestId = Guid.NewGuid().ToString("D");
        string legacy = "{\"items\":[{\"seasonId\":\"season-01\",\"runId\":\"old-run\",\"requestId\":\"" + requestId + "\",\"score\":123}]}";
        string key = QueueKey("dev." + Guid.NewGuid().ToString("D"));
        PlayerPrefs.SetString(key, legacy);
        object queue = InvokeStatic(typeof(BossRankingClient), "ReadQueue", key);
        object pending = ((System.Collections.IList)GetPublic(queue, "items"))[0];
        Assert.That(GetPublic(pending, "hasRecordLoadout"), Is.False);
        // Unity may materialize a missing inline class. The explicit marker,
        // rather than that object's nullness, determines the original wire format.
        // Saving a second run rewrites the whole queue with the newer class definition.
        InvokeStatic(typeof(BossRankingClient), "SaveQueue", key, queue);
        queue = InvokeStatic(typeof(BossRankingClient), "ReadQueue", key);
        pending = ((System.Collections.IList)GetPublic(queue, "items"))[0];
        Assert.That(GetPublic(pending, "hasRecordLoadout"), Is.False);
        object body = Request("season-01", "old-run", 123, requestId,
            (bool)GetPublic(pending, "hasRecordLoadout") ? (BossRecordLoadout)GetPublic(pending, "recordLoadout") : null);

        Assert.That(JsonUtility.ToJson(body), Is.EqualTo("{\"seasonId\":\"season-01\",\"runId\":\"old-run\",\"requestId\":\"" + requestId + "\",\"score\":123}"));
        Assert.That(JsonUtility.ToJson(body), Does.Not.Contain("recordLoadout"),
            "A response-lost retry must have the same idempotency hash as the already accepted old request.");
    }

    [Test]
    public void NewTransportRequestOwnsItsDeepCopyBeforeCredentialsOrNetworkAwait()
    {
        BossRecordLoadout source = new() { heroId = "hero-test", heroLevel = 7,
            skills = new[] { new BossRecordSkill { skillId = 2, level = 4 } } };
        object request = Request("season-01", "run", 123, Guid.NewGuid().ToString("D"), source);
        string serialized = JsonUtility.ToJson(request);
        source.heroId = "changed";
        source.skills[0].level = 20;
        source.skills = Array.Empty<BossRecordSkill>();

        Assert.That(JsonUtility.ToJson(request), Is.EqualTo(serialized));
        Assert.That(serialized, Does.Contain("\"recordLoadout\":{\"schemaVersion\":1,\"heroId\":\"hero-test\",\"heroLevel\":7,\"skills\":[{\"skillId\":2,\"level\":4}]}"));
    }

    [Test]
    public void OldRankingEntriesAndNewRecordEntriesBothDeserialize()
    {
        BossRankingEntry old = JsonUtility.FromJson<BossRankingEntry>("{\"playerId\":\"player\",\"score\":123}");
        Assert.That(old.recordLoadout == null || string.IsNullOrEmpty(old.recordLoadout.heroId), Is.True,
            "A missing inline record can be materialized by Unity, but must not become a valid invented loadout.");
        BossRankingEntry current = JsonUtility.FromJson<BossRankingEntry>("{\"playerId\":\"player\",\"score\":123,\"seasonId\":\"season-01\",\"recordId\":\"run-id\",\"recordedAt\":42,\"recordLoadout\":{\"schemaVersion\":1,\"heroId\":\"hero-test\",\"heroLevel\":7,\"skills\":[{\"skillId\":0,\"level\":0}]}}");
        Assert.That(current.recordId, Is.EqualTo("run-id"));
        Assert.That(current.seasonId, Is.EqualTo("season-01"));
        Assert.That(current.recordedAt, Is.EqualTo(42));
        Assert.That(current.recordLoadout.skills[0].level, Is.Zero);
    }

    [TestCase("BOSS_RECORD_LOADOUT_INVALID", true)]
    [TestCase("BOSS_RUN_INVALID", true)]
    [TestCase("SERVICE_UNAVAILABLE", false)]
    public void PermanentLoadoutRejectionDoesNotBlockTheDurableQueue(string code, bool terminal)
        => Assert.That(InvokeStatic(typeof(BossRankingClient), "IsFinalRejection", code), Is.EqualTo(terminal));

    BossRunSession CreateRun(out HeroManager hero, out HeroProgressManager progress,
        out SkillManager skills, out SkillTraitUpgradeManager traits)
    {
        GameStateManager state = Create<GameStateManager>(true);
        HeroData data = Track(ScriptableObject.CreateInstance<HeroData>());
        Set(data, "heroId", "hero-test");
        hero = Create<HeroManager>();
        Set(hero, "heroDataSO", new[] { data });
        progress = Create<HeroProgressManager>();
        progress.SetDataStore(new HeroStore(new UserHeroCollectionData { selectedHeroId = "hero-test",
            heroes = new List<HeroProgressData> { new() { heroId = "hero-test", isOwned = true, level = 7 } } }));
        skills = Create<SkillManager>();
        Set(skills, "runtimeSkillSlots", new List<SkillManager.RuntimeSkillSlot>
            { Slot(2, true, true), Slot(0, true, true), Slot(4, true, false), Slot(5, false, false) });
        traits = Create<SkillTraitUpgradeManager>();
        SkillTraitState second = new();
        Set(second, "skillId", 2);
        second.TryAcquireNode(10, 1);
        second.TryAcquireNode(10, 3);
        Set(traits, "skillTraitStates", new List<SkillTraitState> { second });
        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 180f);
        Set(profile, "endImmediatelyAtDuration", true);
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "bossData", Track(ScriptableObject.CreateInstance<MonsterData>()));
        Set(content, "combatProfile", profile);
        Set(content, "durationSeconds", 180f);
        BossRunSession run = Create<BossRunSession>();
        Set(run, "content", content);
        run.ConfigureSeason("test-record", "dev", "test-" + Guid.NewGuid().ToString("D"));
        run.OpenPreview();
        Assert.That(run.AuthorizeRun(new BossRunStartResponse { seasonId = "test-record", contentId = content.ContentId,
            runId = Guid.NewGuid().ToString("D"), serverNow = 1, endsAt = 1000 }), Is.True);
        Assert.That(run.TryBeginRun(), Is.True);
        state.SetState(GameState.Playing);
        return run;
    }

    static SkillManager.RuntimeSkillSlot Slot(int id, bool unlocked, bool active)
    {
        SkillManager.RuntimeSkillSlot slot = new();
        Set(slot, "skillId", id);
        slot.SetState(unlocked, active);
        return slot;
    }

    T Create<T>(bool active = false) where T : Component
    {
        GameObject root = Track(new GameObject(typeof(T).Name));
        root.SetActive(active);
        return root.AddComponent<T>();
    }
    T Track<T>(T value) where T : UnityEngine.Object { created.Add(value); return value; }
    string QueueKey(string owner) { string key = "boss.ranking.pending.v2." + owner; preferenceKeys.Add(key); return key; }
    static object Request(string season, string run, long score, string id, BossRecordLoadout loadout)
        => InvokeStatic(typeof(RemotePlayerDataStore), "CreateBossScoreSubmitRequest", season, run, score, id, loadout);
    static object GetPublic(object target, string field) => target.GetType().GetField(field).GetValue(target);
    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    static void SetAuto(object target, string property, object value) => Set(target, "<" + property + ">k__BackingField", value);
    static object Invoke(object target, string method, params object[] args) => target.GetType().GetMethod(method, PrivateInstance).Invoke(target, args);
    static object InvokeStatic(Type type, string method, params object[] args) => type.GetMethod(method, PrivateStatic).Invoke(null, args);

    sealed class HeroStore : IHeroProgressDataStore
    {
        readonly UserHeroCollectionData data;
        public HeroStore(UserHeroCollectionData data) => this.data = data;
        public Task<UserHeroCollectionData> LoadAsync(CancellationToken token = default) => Task.FromResult(data);
        public Task SaveAsync(UserHeroCollectionData data, CancellationToken token = default) => Task.CompletedTask;
    }
}
#endif
