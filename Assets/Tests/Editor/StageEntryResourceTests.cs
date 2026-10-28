#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class StageEntryResourceTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<Object> created = new();
    object previousBackendState, previousHandshake, previousClient, previousToast;
    string directory;
    CurrencyManager currency;
    GameStateManager state;
    GameStartSetupManager setup;
    StageManager stages;
    StageProgressManager stageProgress;
    StageSpawnProfile profile;
    GameObject levelSelect;
    ToastMessage toast;
    RecordingServer server;
    int transitions;

    [SetUp]
    public void SetUp()
    {
        previousBackendState = GetStatic(typeof(BackendSession), "state");
        previousHandshake = GetStatic(typeof(BackendSession), "handshakeResult");
        previousClient = GetStatic(typeof(PlayerProgressionClient), "instance");
        previousToast = GetStatic(typeof(ToastMessage), "instance");
        SetStatic(typeof(BackendSession), "state", BackendSessionState.Ready);
        SetStatic(typeof(BackendSession), "handshakeResult", null);
        directory = Path.Combine(Path.GetTempPath(), "project-s-entry-" + Guid.NewGuid().ToString("N"));
        transitions = 0;
        currency = Create<CurrencyManager>();
        currency.nowEnerge = 30;
        currency.dungeonKey = 1;
        toast = Create<ToastMessage>();
        SetStatic(typeof(ToastMessage), "instance", toast);
        UserProfileManager player = Create<UserProfileManager>();
        Set(player, "cachedData", new UserProfileData { level = 10 });
        Set(player, "isLoaded", true);
        state = Create<GameStateManager>();
        state.StateChanged += _ => transitions++;
        SkillManager skills = Create<SkillManager>();
        SkillProgressManager progress = Create<SkillProgressManager>();
        progress.SetDataStore(new MemorySkillStore());
        setup = Create<GameStartSetupManager>();
        Set(setup, "gameStateManager", state);
        Set(setup, "heroManager", Create<HeroManager>());
        Set(setup, "skillManager", skills);
        Set(setup, "skillProgressManager", progress);
        Set(setup, "resetRuntimeBeforeStart", false);
        Set(setup, "enterPlayModeOnStart", false);
        StageScript stage = Create<StageScript>();
        profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        levelSelect = Track(new GameObject("Level selection"));
        stageProgress = Create<StageProgressManager>();
        stages = Create<StageManager>();
        Set(stages, "stages", new[] { stage });
        Set(stages, "currentStageIndex", 0);
        Set(stages, "currentStageProfile", profile);
        Set(stages, "stageProgressManager", stageProgress);
        Set(stages, "levelSelectRoot", levelSelect);
        Set(stages, "gameStartSetupManager", setup);
        server = new RecordingServer();
        PlayerProgressionClient client = Create<PlayerProgressionClient>();
        SetStatic(typeof(PlayerProgressionClient), "instance", client);
        client.ConfigureForTesting(server, "dev", "entry-test", directory);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        created.Clear();
        SetStatic(typeof(BackendSession), "state", previousBackendState);
        SetStatic(typeof(BackendSession), "handshakeResult", previousHandshake);
        SetStatic(typeof(PlayerProgressionClient), "instance", previousClient);
        SetStatic(typeof(ToastMessage), "instance", previousToast);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Time.timeScale = 1;
    }

    [TestCase(0)]
    [TestCase(4)]
    public void StageButtonWithInsufficientEnergyOnlyShowsToast(int energy)
    {
        currency.nowEnerge = energy;
        stages.StartSelectedLevel();
        AssertRejected(ToastMessageMenu.NotEnoughEnergy);
        Assert.That(server.Requests, Is.Empty, "Reject before any network request or entry preparation.");
        Assert.That(currency.NowEnerge, Is.EqualTo(energy));
    }

    [TestCase(101)]
    [TestCase(102)]
    public void DungeonButtonWithNoKeysOnlyShowsToast(int stageNumber)
    {
        SelectLevel_DailyDungeon dungeon = CreateDungeon(stageNumber);
        currency.dungeonKey = 0;
        dungeon.OnClickStartDungeon();
        AssertRejected(ToastMessageMenu.NotEnoughDungeonKey);
        Assert.That(dungeon.gameObject.activeSelf, Is.True);
        Assert.That(server.Requests, Is.Empty);
        Assert.That(currency.DungeonKey, Is.Zero);
    }

    [TestCase(1, "NOT_ENOUGH_ENERGY", ToastMessageMenu.NotEnoughEnergy)]
    [TestCase(101, "NOT_ENOUGH_DUNGEONKEY", ToastMessageMenu.NotEnoughDungeonKey)]
    [TestCase(102, "NOT_ENOUGH_DUNGEONKEY", ToastMessageMenu.NotEnoughDungeonKey)]
    public void StaleBalanceServerRejectionShowsTheResourceToastAndKeepsSelection(
        int stageNumber, string errorCode, ToastMessageMenu expectedToast)
    {
        server.RejectCode = errorCode;
        SelectLevel_DailyDungeon dungeon = null;
        if (stageNumber == 1) stages.StartSelectedLevel();
        else
        {
            dungeon = CreateDungeon(stageNumber);
            dungeon.OnClickStartDungeon();
        }
        AssertRejected(expectedToast);
        if (dungeon != null) Assert.That(dungeon.gameObject.activeSelf, Is.True);
        Assert.That(server.Requests, Has.Count.EqualTo(1));
        Assert.That(server.Requests[0].action, Is.EqualTo("start"));
    }

    [Test]
    public void ExactEnergyCostStartsStageAndClosesSelectionOnlyAfterAcceptance()
    {
        currency.nowEnerge = 5;
        currency.dungeonKey = 0;
        server.BeforeResponse = () => Assert.That(levelSelect.activeSelf, Is.True);
        stages.StartSelectedLevel();
        Assert.That(state.IsPlaying, Is.True);
        Assert.That(levelSelect.activeSelf, Is.False);
        Assert.That(server.Requests.ConvertAll(request => request.action), Is.EqualTo(new[] { "start", "begin" }));
        Assert.That(currency.NowEnerge, Is.EqualTo(5), "The client precheck must not charge the server-owned cost again.");
        Assert.That(toast.gameObject.activeSelf, Is.False);
    }

    [TestCase(101)]
    [TestCase(102)]
    public void OneDungeonKeyAllowsEntryEvenWithNoEnergy(int stageNumber)
    {
        currency.nowEnerge = 0;
        SelectLevel_DailyDungeon dungeon = CreateDungeon(stageNumber);
        dungeon.OnClickStartDungeon();
        Assert.That(state.IsPlaying, Is.True);
        Assert.That(dungeon.gameObject.activeSelf, Is.False);
        Assert.That(server.Requests.ConvertAll(request => request.action), Is.EqualTo(new[] { "start", "begin" }));
        Assert.That(currency.DungeonKey, Is.EqualTo(1), "The server alone consumes the dungeon key.");
        Assert.That(toast.gameObject.activeSelf, Is.False);
    }

    void AssertRejected(ToastMessageMenu menu)
    {
        Assert.That(toast.gameObject.activeSelf, Is.True);
        Assert.That(Get(toast, "lastMenu"), Is.EqualTo(menu));
        Assert.That(levelSelect.activeSelf, Is.True);
        Assert.That(transitions, Is.Zero);
        Assert.That(Get(setup, "stagePreparation"), Is.Null);
        Assert.That(Get(setup, "entryLoading"), Is.Null);
    }

    SelectLevel_DailyDungeon CreateDungeon(int stageNumber)
    {
        Set(profile, "stageNumber", stageNumber);
        var entry = new DailyDungeonLevelEntry();
        Set(entry, "stageProfile", profile);
        var config = new DailyDungeonConfig();
        Set(config, "dungeonType", stageNumber == 101 ? DailyDungeonType.Gold : DailyDungeonType.Gem);
        Set(config, "levels", new[] { entry });
        SelectLevel_DailyDungeon dungeon = Create<SelectLevel_DailyDungeon>();
        Set(dungeon, "currentConfig", config);
        Set(dungeon, "gameStartSetupManager", setup);
        Set(dungeon, "currencyManager", currency);
        Set(dungeon, "stageProgressManager", stageProgress);
        dungeon.gameObject.SetActive(true);
        return dungeon;
    }

    T Create<T>() where T : Component
    {
        var root = Track(new GameObject(typeof(T).Name));
        root.SetActive(false);
        return root.AddComponent<T>();
    }

    T Track<T>(T value) where T : Object { created.Add(value); return value; }
    static object Get(object target, string field) => target.GetType().GetField(field, PrivateInstance).GetValue(target);
    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    static object GetStatic(Type type, string field) => type.GetField(field, PrivateStatic).GetValue(null);
    static void SetStatic(Type type, string field, object value) => type.GetField(field, PrivateStatic).SetValue(null, value);

    sealed class MemorySkillStore : ISkillProgressDataStore
    {
        public Task<UserSkillCollectionData> LoadAsync(CancellationToken token = default) => Task.FromResult(new UserSkillCollectionData());
        public Task SaveAsync(UserSkillCollectionData data, CancellationToken token = default) => Task.CompletedTask;
    }

    sealed class RecordingServer : IRemotePlayerProgressionDataStore
    {
        public readonly List<RemoteBattleRunRequest> Requests = new();
        public string RejectCode;
        public Action BeforeResponse;
        RemoteBattleRun run;
        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The test client is already initialized.");
        public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            BeforeResponse?.Invoke();
            if (RejectCode != null) throw new RemotePlayerApiException(409, RejectCode, "{}");
            if (request.action == "start")
                run = new RemoteBattleRun { runId = request.requestId, contentId = request.contentId,
                    stageNumber = request.stageNumber, stageLevel = request.stageLevel, status = "PREPARING" };
            else if (request.action == "begin") run.status = "RUNNING";
            return Task.FromResult(new RemotePlayerProgressionResponse { run = run });
        }
    }
}
#endif
