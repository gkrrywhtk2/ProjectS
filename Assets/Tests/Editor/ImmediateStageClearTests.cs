#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ImmediateStageClearTests
{
    const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> created = new();
    string directory;
    object previousBackendState;
    object previousClient;
    GameStateManager state;
    MonsterManager monsters;
    ResultManager result;
    PauseController pause;
    GameObject pauseRoot;
    PlayerProgressionClient client;
    RecordingServer server;
    int projections;

    [SetUp]
    public void SetUp()
    {
        projections = 0;
        previousBackendState = typeof(BackendSession).GetField("state", StaticFields).GetValue(null);
        previousClient = typeof(PlayerProgressionClient).GetField("instance", StaticFields).GetValue(null);
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, BackendSessionState.Ready);
        directory = Path.Combine(Path.GetTempPath(), "project-s-immediate-clear-" + Guid.NewGuid().ToString("N"));
        state = Create<GameStateManager>();
        Box_Health health = Create<Box_Health>();
        Set(health, "maxHealth", 100f);
        Set(health, "nowHealth", 75f);
        result = Create<ResultManager>();
        Set(result, "gameStateManager", state);
        Set(result, "minimumResultLoadingSeconds", 0f);
        monsters = Create<MonsterManager>();
        Set(monsters, "gameStateManager", state);
        Set(monsters, "heroHealth", health);
        Set(monsters, "resultManager", result);
        MonsterSpawner spawner = Create<MonsterSpawner>();
        Set(monsters, "monsterSpawner", spawner);
        GameObject livingMonster = Track(new GameObject("Remaining monster"));
        livingMonster.transform.SetParent(spawner.transform);
        pauseRoot = Track(new GameObject("Pause menu"));
        pause = Create<PauseController>();
        Set(pause, "gameStateManager", state);
        Set(pause, "monsterManager", monsters);
        Set(pause, "resultManager", result);
        Set(pause, "pauseRoot", pauseRoot);
        client = Create<PlayerProgressionClient>();
        typeof(PlayerProgressionClient).GetField("instance", StaticFields).SetValue(null, client);
        server = new RecordingServer();
        client.ConfigureForTesting(server, "dev", "test-player", directory,
            projection: _ => { projections++; return Task.CompletedTask; });
    }

    [TearDown]
    public void TearDown()
    {
        BattleWaveProgress.Reset(null);
        // The settlement overlay is a separate root created by ResultManager.
        GameObject overlay = result != null ? Get(result, "settlementStatus") as GameObject : null;
        if (overlay != null) UnityEngine.Object.DestroyImmediate(overlay);
        if (result != null) Set(result, "settlementStatus", null);
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        created.Clear();
        typeof(PlayerProgressionClient).GetField("instance", StaticFields).SetValue(null, previousClient);
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, previousBackendState);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Time.timeScale = 1f;
    }

    [TestCase(2, 20)]
    [TestCase(101, 10)]
    [TestCase(102, 10)]
    public void PauseButtonSettlesTheCurrentStageWithFullWavesAndCurrentHealthOnce(int stageNumber, int waves)
    {
        StageSpawnProfile profile = PrepareRun(stageNumber, waves);
        string runId = client.ActiveRun.runId;
        state.SetState(GameState.Playing);
        state.PauseGame();

        pause.ClearCurrentStageFromButton();
        pause.ClearCurrentStageFromButton();

        Assert.That(state.IsClear, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(pauseRoot.activeSelf, Is.False);
        Assert.That(server.Requests, Has.Count.EqualTo(2));
        RemoteBattleRunRequest request = server.Requests[0];
        Assert.That(request.action, Is.EqualTo("settle"));
        Assert.That(request.runId, Is.EqualTo(runId));
        Assert.That(request.finishReason, Is.EqualTo("Clear"));
        Assert.That(request.completedWaves, Is.EqualTo(waves));
        Assert.That(request.healthPermille, Is.EqualTo(750), "The shortcut must preserve the normal health-based reward tier.");
        Assert.That(server.Requests[1].action, Is.EqualTo("acknowledge"));
        Assert.That(server.Requests[1].receiptIds, Is.EqualTo(new[] { runId }));
        Assert.That(projections, Is.EqualTo(1), "Apply the authoritative settlement once.");
        Assert.That(client.ActiveRun, Is.Null);
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        Assert.That(Get(result, "pendingRewardsGranted"), Is.True);
        Assert.That(result.PendingRewards, Has.Count.EqualTo(1));
        Assert.That(result.PendingRewards[0].Item.ItemType, Is.EqualTo(RewardItemType.PlayerExp));
        Assert.That(result.PendingRewards[0].Count, Is.EqualTo(150));
        Assert.That(result.transform.Find("PlayerExpSummary"), Is.Null);
        Assert.That(UnityEngine.Object.FindObjectsByType<PlayerProgressionPresentation>(FindObjectsInactive.Include,
            FindObjectsSortMode.None), Is.Empty, "Victory must be the final result UI even when the player levels up.");
        Assert.That(monsters.CurrentStartedWave, Is.EqualTo(waves));
        var spawner = (MonsterSpawner)Get(monsters, "monsterSpawner");
        Assert.That(spawner.transform.GetChild(0).gameObject.activeSelf, Is.False);

        monsters.ApplyStageSpawnProfile(profile);
        Assert.That(BattleWaveProgress.GetCompletedWaves(profile.TargetDurationSeconds), Is.Zero,
            "A new run must not inherit the skipped run's completed waves.");
    }

    [TestCase(GameState.Ready)]
    [TestCase(GameState.Playing)]
    [TestCase(GameState.GameOver)]
    [TestCase(GameState.Clear)]
    public void PauseButtonDoesNothingOutsidePause(GameState initial)
    {
        PrepareRun(1, 20);
        state.SetState(initial);
        pause.ClearCurrentStageFromButton();
        Assert.That(state.CurrentState, Is.EqualTo(initial));
        Assert.That(server.Requests, Is.Empty);
        Assert.That(pauseRoot.activeSelf, Is.True);
    }

    [TestCase(150)]
    [TestCase(0)]
    public void ConfirmedPlayerExpUsesTheExistingRewardFrame(int earnedExp)
    {
        PrepareRun(1, 20);
        server.EarnedExp = earnedExp;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab").GetComponent<ItemFrameData>();
        var frameRoot = Track(new GameObject("Reward frames", typeof(RectTransform)));
        frameRoot.transform.SetParent(result.transform, false);
        Set(result, "itemFrameRoot", frameRoot.transform);
        Set(result, "itemFramePrefab", prefab);
        state.SetState(GameState.Playing);
        state.PauseGame();

        pause.ClearCurrentStageFromButton();
        result.GrantPendingRewards();

        Assert.That(projections, Is.EqualTo(1), "The EXP frame only displays an already committed award.");
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        Assert.That(result.transform.Find("PlayerExpSummary"), Is.Null);
        ItemFrameData[] frames = frameRoot.GetComponentsInChildren<ItemFrameData>(true);
        Assert.That(frames, Has.Length.EqualTo(earnedExp > 0 ? 1 : 0));
        if (earnedExp == 0) return;

        RewardItemData reward = result.PendingRewards[0].Item;
        Assert.That(frames[0].name, Is.EqualTo("ItemFrame02_Basic_OffWhite(Clone)"));
        Assert.That(frames[0].count.text, Is.EqualTo(earnedExp.ToString()));
        Assert.That(frames[0].itemIcon.sprite, Is.SameAs(reward.Icon));
        Assert.That(reward.Icon, Is.Not.Null);
        Assert.That(frames[0].count.font, Is.SameAs(prefab.count.font));
        Assert.That(frames[0].showAnim.runtimeAnimatorController, Is.SameAs(prefab.showAnim.runtimeAnimatorController));
        Assert.That(frames[0].bg.color, Is.EqualTo(reward.Bg));
        Assert.That(frames[0].border.color, Is.EqualTo(reward.Border));
    }

    [Test]
    public void MissingCurrentProfileLeavesThePauseMenuAvailable()
    {
        state.SetState(GameState.Playing);
        state.PauseGame();
        pause.ClearCurrentStageFromButton();
        Assert.That(state.IsPaused, Is.True);
        Assert.That(pauseRoot.activeSelf, Is.True);
        Assert.That(server.Requests, Is.Empty);
    }

    [Test]
    public void AServerRunForAnotherStageCannotBeCleared()
    {
        PrepareRun(1, 20);
        client.ActiveRun.stageLevel++;
        state.SetState(GameState.Playing);
        state.PauseGame();
        LogAssert.Expect(LogType.Warning, "[MonsterManager] Immediate clear requires the current stage's running server battle.");
        pause.ClearCurrentStageFromButton();
        Assert.That(state.IsPaused, Is.True);
        Assert.That(pauseRoot.activeSelf, Is.True);
        Assert.That(server.Requests, Is.Empty);
        Assert.That(BattleWaveProgress.GetCompletedWaves(400), Is.Zero);
    }

    [Test]
    public async Task FailedAcknowledgementKeepsVictoryAndRetriesWithoutAProgressionPopup()
    {
        PrepareRun(1, 20);
        state.SetState(GameState.Playing);
        state.PauseGame();
        server.FailNextAcknowledgement = true;
        LogAssert.Expect(LogType.Warning, "[PlayerProgression] Receipt acknowledgement is pending: Test acknowledgement interrupted.");

        pause.ClearCurrentStageFromButton();
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        Assert.That(state.IsClear, Is.True);
        Assert.That(server.Requests, Has.Count.EqualTo(2));

        await client.AcknowledgePendingReceiptsAsync();

        Assert.That(server.Requests, Has.Count.EqualTo(3));
        Assert.That(server.Requests[2].action, Is.EqualTo("acknowledge"));
        Assert.That(server.Requests[2].requestId, Is.EqualTo(server.Requests[1].requestId));
        Assert.That(projections, Is.EqualTo(1), "Retry acknowledgement without settling or granting the battle twice.");
        Assert.That(UnityEngine.Object.FindObjectsByType<PlayerProgressionPresentation>(FindObjectsInactive.Include,
            FindObjectsSortMode.None), Is.Empty);
    }

    [Test]
    public async Task SettlementUsesCommonLoadingAndPresentsVictoryOnlyAfterItCloses()
    {
        PrepareRun(1, 20);
        PlayLoading loading = Create<PlayLoading>();
        loading.name = PlayLoading.CommonLoadingObjectName;
        server.SettlementRelease = new TaskCompletionSource<bool>();
        server.WhenSending = action =>
        {
            Assert.That(loading.gameObject.activeSelf, Is.EqualTo(action == "settle"));
            Assert.That(Get(result, "hasPresentedResult"), Is.EqualTo(action == "acknowledge"));
        };
        state.SetState(GameState.Playing);
        state.PauseGame();

        pause.ClearCurrentStageFromButton();

        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(loading.gameObject.activeSelf, Is.True);
        Assert.That(Get(result, "settlementStatus"), Is.Null, "No extra confirming-rewards overlay should be created.");
        Assert.That(Get(result, "hasPresentedResult"), Is.False);
        server.SettlementRelease.SetResult(true);
        Assert.That(await (Task<bool>)Get(result, "resultSaveTask"), Is.True);
        Assert.That(loading.gameObject.activeSelf, Is.False);
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        Assert.That(projections, Is.EqualTo(1));
    }

    [Test]
    public async Task MinimumLoadingTimeUsesRealTimeAndDoesNotWaitForAcknowledgement()
    {
        PrepareRun(1, 20);
        PlayLoading loading = Create<PlayLoading>();
        Set(result, "minimumResultLoadingSeconds", 0.05f);
        server.AcknowledgementRelease = new TaskCompletionSource<bool>();
        var acknowledgementStarted = new TaskCompletionSource<bool>();
        server.WhenSending = action => { if (action == "acknowledge") acknowledgementStarted.SetResult(true); };
        state.SetState(GameState.Playing);
        state.PauseGame();
        var timer = System.Diagnostics.Stopwatch.StartNew();

        pause.ClearCurrentStageFromButton();

        Assert.That(loading.gameObject.activeSelf, Is.True);
        Assert.That(Get(result, "hasPresentedResult"), Is.False);
        await acknowledgementStarted.Task;
        Assert.That(timer.Elapsed.TotalSeconds, Is.GreaterThanOrEqualTo(0.04));
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(loading.gameObject.activeSelf, Is.False, "Receipt acknowledgement must not reopen Common_Loading.");
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
        server.AcknowledgementRelease.SetResult(true);
        Assert.That(await (Task<bool>)Get(result, "resultSaveTask"), Is.True);
    }

    [Test]
    public async Task VictoryWaitsForOtherCommonLoadingRequestsToFinish()
    {
        PrepareRun(1, 20);
        PlayLoading loading = Create<PlayLoading>();
        state.SetState(GameState.Playing);
        state.PauseGame();
        using (PlayLoading.BeginBackendRequest())
        {
            pause.ClearCurrentStageFromButton();
            Assert.That(loading.gameObject.activeSelf, Is.True);
            Assert.That(Get(result, "hasPresentedResult"), Is.False);
            Assert.That(server.Requests, Has.Count.EqualTo(1));
        }
        Assert.That(await (Task<bool>)Get(result, "resultSaveTask"), Is.True);
        Assert.That(loading.gameObject.activeSelf, Is.False);
        Assert.That(Get(result, "hasPresentedResult"), Is.True);
    }

    [Test]
    public async Task FailedSettlementClosesCommonLoadingAndCanRetryTheSameReceipt()
    {
        PrepareRun(1, 20);
        PlayLoading loading = Create<PlayLoading>();
        server.FailNextSettlement = true;
        state.SetState(GameState.Playing);
        state.PauseGame();
        LogAssert.Expect(LogType.Warning, "[ResultManager] Battle settlement needs retry: Test settlement interrupted.");

        pause.ClearCurrentStageFromButton();

        Assert.That(await (Task<bool>)Get(result, "resultSaveTask"), Is.False);
        Assert.That(loading.gameObject.activeSelf, Is.False);
        Assert.That(Get(result, "hasPresentedResult"), Is.False);
        Assert.That(((GameObject)Get(result, "settlementStatus")).activeSelf, Is.True);
        ((UnityEngine.UI.Button)Get(result, "settlementRetry")).onClick.Invoke();
        Assert.That(await (Task<bool>)Get(result, "resultSaveTask"), Is.True);
        Assert.That(loading.gameObject.activeSelf, Is.False);
        Assert.That(((GameObject)Get(result, "settlementStatus")).activeSelf, Is.False);
        Assert.That(server.Requests[1].requestId, Is.EqualTo(server.Requests[0].requestId));
        Assert.That(projections, Is.EqualTo(1));
    }

    StageSpawnProfile PrepareRun(int stageNumber, int waves)
    {
        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "stageNumber", stageNumber);
        Set(profile, "stageLevel", 3);
        Set(profile, "playMode", StagePlayMode.WaveSurvival);
        Set(profile, "targetWaveCount", waves);
        Set(profile, "waveDurationSeconds", 20f);
        monsters.ApplyStageSpawnProfile(profile);
        Set(client, "activeRun", new RemoteBattleRun
        {
            runId = Guid.NewGuid().ToString("N"), status = "RUNNING",
            contentId = PlayerContentGate.GetContentId(profile), stageNumber = stageNumber,
            stageLevel = profile.StageLevel, totalWaves = waves, durationSeconds = waves * 20
        });
        return profile;
    }

    T Create<T>() where T : Component
    {
        GameObject root = Track(new GameObject(typeof(T).Name));
        root.SetActive(false);
        return root.AddComponent<T>();
    }

    T Track<T>(T value) where T : UnityEngine.Object { created.Add(value); return value; }
    static void Set(object target, string name, object value) => target.GetType().GetField(name, InstanceFields).SetValue(target, value);
    static object Get(object target, string name) => target.GetType().GetField(name, InstanceFields).GetValue(target);

    sealed class RecordingServer : IRemotePlayerProgressionDataStore
    {
        public readonly List<RemoteBattleRunRequest> Requests = new();
        public bool FailNextAcknowledgement;
        public bool FailNextSettlement;
        public int EarnedExp = 150;
        public TaskCompletionSource<bool> SettlementRelease;
        public TaskCompletionSource<bool> AcknowledgementRelease;
        public Action<string> WhenSending;
        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The test run is already initialized.");

        public async Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            using var loading = PlayLoading.BeginBackendRequest();
            WhenSending?.Invoke(request.action);
            if (request.action == "acknowledge")
            {
                if (AcknowledgementRelease != null) await AcknowledgementRelease.Task;
                if (FailNextAcknowledgement)
                {
                    FailNextAcknowledgement = false;
                    throw new IOException("Test acknowledgement interrupted.");
                }
                return new RemotePlayerProgressionResponse();
            }
            if (SettlementRelease != null) await SettlementRelease.Task;
            if (FailNextSettlement)
            {
                FailNextSettlement = false;
                throw new IOException("Test settlement interrupted.");
            }
            return new RemotePlayerProgressionResponse
            {
                receipt = new PlayerProgressionReceipt
                {
                    receiptId = request.runId, runId = request.runId, beforeLevel = 1, afterLevel = 2, earnedExp = EarnedExp,
                    newContentIds = new[] { PlayerContentAccess.DailyGold }
                }
            };
        }
    }
}
#endif
