#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class BossCombatPreparationTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    const string SelectedEffectFlag = "tests.boss.preparation.selected-effect";
    readonly List<Object> created = new();
    readonly List<Task<bool>> preparations = new();
    readonly List<TaskCompletionSource<bool>> pendingAuthorizations = new();
    SynchronizationContext previousContext;
    PumpContext context;
    GameStateManager state;
    GameTimeManager clock;
    GameRuntimeResetter resetter;
    GameStartSetupManager setup;
    HeroInGameLevel level;
    ChoiceSkillManager choice;
    SkillTraitUpgradeManager upgrades;
    SkillTraitState traitState;
    BossLevelTestSkillRuntime runtime;
    BossRunSession session;
    PlayLoading loading;
    int playingTransitions;
    UserProfileManager playerProfile;

    [SetUp]
    public void SetUp()
    {
        playingTransitions = 0;
        previousContext = SynchronizationContext.Current;
        context = new PumpContext();
        SynchronizationContext.SetSynchronizationContext(context);
        playerProfile = Create<UserProfileManager>();
        playerProfile.SetDataStore(new MemoryProfileStore(10));
        playerProfile.EnsureLoaded();
        state = Create<GameStateManager>();
        runtime = Create<BossLevelTestSkillRuntime>();
        SkillManager skills = Create<SkillManager>();
        SkillDefinitionSO definition = Track(ScriptableObject.CreateInstance<SkillDefinitionSO>());
        SkillManager.RuntimeSkillSlot slot = new();
        Set(slot, "skillDefinition", definition);
        Set(slot, "runtimeManager", runtime);
        slot.SetState(true, true);
        Assert.That(skills.RegisterSkill(slot), Is.True);

        SkillProgressManager progress = Create<SkillProgressManager>();
        progress.SetDataStore(new MemorySkillStore(new UserSkillCollectionData
        {
            skills = new List<SkillProgressData> { new() { skillId = 0, isOwned = true, level = 1 } }
        }));
        HeroManager hero = Create<HeroManager>();
        HeroData heroData = Track(ScriptableObject.CreateInstance<HeroData>());
        Set(heroData, "heroId", "hero_shuri");
        Set(heroData, "startingSkills", new[] { new HeroStartingSkillState() });
        Set(hero, "heroDataSO", new[] { heroData });
        Set(hero, "baseHeroStatus", Create<BaseHeroStatus>());
        Set(hero, "skillManager", skills);
        HeroProgressManager heroProgress = Create<HeroProgressManager>();
        heroProgress.SetDataStore(new MemoryHeroStore());
        Set(hero, "heroProgressManager", heroProgress);

        upgrades = Create<SkillTraitUpgradeManager>();
        traitState = new SkillTraitState();
        Set(upgrades, "skillManager", skills);
        Set(upgrades, "skillTraitStates", new List<SkillTraitState> { traitState });
        RandomSkillFrame frame = Create<RandomSkillFrame>();
        Set(frame, "useUiBorderEffect", false);
        Set(frame, "useCardEffects", false);
        choice = Create<ChoiceSkillManager>();
        Set(choice, "gameStateManager", state);
        Set(choice, "skillManager", skills);
        Set(choice, "skillTraitUpgradeManager", upgrades);
        Set(choice, "randomSkillFrame_Prefab", frame);
        level = Create<HeroInGameLevel>();
        Set(level, "choiceSkillManager", choice);
        level.ResetRuntimeState();
        clock = Create<GameTimeManager>();
        Set(clock, "gameStateManager", state);
        Invoke(clock, "OnEnable");

        resetter = Create<GameRuntimeResetter>();
        Set(resetter, "gameStateManager", state);
        Set(resetter, "gameTimeManager", clock);
        Set(resetter, "heroInGameLevel", level);
        Set(resetter, "skillManager", skills);
        Set(resetter, "skillTraitUpgradeManager", upgrades);
        Set(resetter, "choiceSkillManager", choice);
        Set(resetter, "heroManager", hero);
        MonsterManager monsters = Create<MonsterManager>();
        Set(monsters, "gameStateManager", state);
        Set(monsters, "gameTimeManager", clock);
        setup = Create<GameStartSetupManager>();
        Set(setup, "heroManager", hero);
        Set(setup, "skillManager", skills);
        Set(setup, "skillProgressManager", progress);
        Set(setup, "gameStateManager", state);
        Set(setup, "gameRuntimeResetter", resetter);
        Set(setup, "monsterManager", monsters);
        Set(setup, "heroInGameLevel", level);
        Set(setup, "enterPlayModeOnStart", false);
        Set(setup, "resetRuntimeBeforeStart", false); // Boss preparation must still force a clean reset.
        Set(state, "skillManager", skills);
        Set(state, "skillProgressManager", progress);
        state.gameObject.SetActive(true); // TryBeginRun resolves the actual active game state.
        state.StateChanged += next => playingTransitions += next == GameState.Playing ? 1 : 0;

        StageSpawnProfile profile = Track(ScriptableObject.CreateInstance<StageSpawnProfile>());
        Set(profile, "recordStageClearProgress", false);
        Set(profile, "localOnlyResult", true);
        Set(profile, "playMode", StagePlayMode.TimedSurvival);
        Set(profile, "targetDurationSeconds", 180f);
        Set(profile, "endImmediatelyAtDuration", true);
        BossContentConfig content = Track(ScriptableObject.CreateInstance<BossContentConfig>());
        Set(content, "combatProfile", profile);
        Set(content, "bossData", Track(ScriptableObject.CreateInstance<MonsterData>()));
        session = Create<BossRunSession>();
        Set(session, "content", content);
        session.ConfigureSeason("season-01", "dev", "preparation-tests");
        session.OpenPreview();
        loading = Create<PlayLoading>();
        Set(loading, "runtimeResetter", resetter);

        if (Object.FindFirstObjectByType<SkillDamageRuntimeCache>() == null)
            created.Add(SkillDamageRuntimeCache.Instance.gameObject);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (resetter != null)
                resetter.ResetForNewGame();
            foreach (TaskCompletionSource<bool> authorization in pendingAuthorizations)
                authorization.TrySetResult(false);
            PumpUntil(() => preparations.TrueForAll(task => task.IsCompleted));
            if (session != null)
                session.ResetToIdle();
            if (clock != null)
                Invoke(clock, "OnDisable");
            for (int i = created.Count - 1; i >= 0; i--)
                if (created[i] != null)
                    Object.DestroyImmediate(created[i]);
        }
        finally
        {
            created.Clear();
            preparations.Clear();
            pendingAuthorizations.Clear();
            PermanentFlagRegistry.SetUnlocked(SelectedEffectFlag, false);
            Time.timeScale = 1f;
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    [Test]
    public void UnderLevelAccountIsRejectedBeforeAuthorizationOrInitialChoices()
    {
        playerProfile.SetDataStore(new MemoryProfileStore(
            PlayerContentAccess.GetRequiredLevel(PlayerContentAccess.SeasonBoss) - 1));
        playerProfile.EnsureLoaded();
        int authorizationCalls = 0;
        Task<bool> preparation = Begin(token =>
        {
            authorizationCalls++;
            return Task.FromResult(true);
        });
        PlayerProgressionPresentation requirement = Object.FindFirstObjectByType<PlayerProgressionPresentation>(FindObjectsInactive.Include);
        if (requirement != null) Track(requirement.gameObject);
        Assert.That(preparation.IsCompletedSuccessfully, Is.True);
        Assert.That(preparation.Result, Is.False);
        Assert.That(authorizationCalls, Is.Zero);
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Preview));
        AssertNotPlaying();
    }

    [Test]
    public void InitialLoadingAuthorizesBeforeThreeChoicesAndTheirEffectsSurviveCombatStart()
    {
        GameObject lobby = Track(new GameObject("Boss Lobby"));
        lobby.SetActive(false);
        BossContentController controller = lobby.AddComponent<BossContentController>();
        Set(controller, "session", session);
        lobby.SetActive(true);
        Set(resetter, "lobbyRoots", new[] { lobby });
        Set(setup, "enterPlayModeOnStart", true);
        int authorizationCalls = 0;
        int validationCalls = 0;
        TaskCompletionSource<bool> authorization = PendingAuthorization();
        Task<bool> preparation = Begin(token =>
        {
            authorizationCalls++;
            Assert.That(runtime.AppliedCount, Is.Zero);
            Assert.That(traitState.GetAcquiredNodeCount(), Is.Zero);
            Assert.That(level.CurrentDisplayLevel, Is.Zero);
            Assert.That(choice.IsChoiceEventOpen, Is.False);
            AssertLoading(true);
            Assert.That(lobby.activeSelf, Is.False, "Entering play UI must disable the real lobby controller.");
            Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Preparing),
                "The lobby controller's OnDisable.Close must not cancel preparation.");
            AssertNotPlaying();
            // Milestone reapplication clears this registry. It must remain intact
            // across the choices and the final transition into combat.
            PermanentFlagRegistry.SetUnlocked(SelectedEffectFlag);
            Authorize();
            return authorization.Task;
        }, canBeginRun: () =>
        {
            validationCalls++;
            Assert.That(runtime.AppliedCount, Is.EqualTo(3));
            Assert.That(traitState.GetAcquiredNodeCount(), Is.EqualTo(3));
            Assert.That(authorizationCalls, Is.EqualTo(1));
            AssertLoading(false);
            return true;
        });

        Assert.That(lobby.activeSelf, Is.False);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Preparing));
        Assert.That(authorizationCalls, Is.EqualTo(1));
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        AssertLoading(true);
        Assert.That(preparation.IsCompleted, Is.False);
        AssertNotPlaying();
        authorization.SetResult(true);
        PumpUntil(() => choice.IsChoiceEventOpen);
        AssertLoading(false);
        Assert.That(validationCalls, Is.Zero);
        ChooseThree(() =>
        {
            Assert.That(authorizationCalls, Is.EqualTo(1));
            Assert.That(validationCalls, Is.Zero);
            AssertLoading(false);
        });
        PumpUntil(() => preparation.IsCompleted);

        Assert.That(preparation.GetAwaiter().GetResult(), Is.True);
        Assert.That(state.IsPlaying, Is.True);
        Assert.That(Get<bool>(clock, "isRunning"), Is.True);
        Assert.That(playingTransitions, Is.EqualTo(1));
        Assert.That(authorizationCalls, Is.EqualTo(1), "Finishing choices must not issue another server request.");
        Assert.That(validationCalls, Is.EqualTo(1));
        AssertLoading(false);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Running));
        Assert.That(runtime.AppliedCount, Is.EqualTo(3));
        Assert.That(traitState.GetAcquiredNodeCount(), Is.EqualTo(3));
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(3));
        Assert.That(level.CurrentExp, Is.Zero);
        Assert.That(PermanentFlagRegistry.IsUnlocked(SelectedEffectFlag), Is.True);
    }

    [Test]
    public void CancelingAnInitialChoiceRollsBackAndARetryStillRequiresThreeNewChoices()
    {
        using var cancellation = new CancellationTokenSource();
        int authorizationCalls = 0;
        Task<bool> canceled = Begin(_ =>
        {
            authorizationCalls++;
            Authorize();
            return Task.FromResult(true);
        }, cancellation.Token);
        PumpUntil(() => choice.IsChoiceEventOpen);
        Choose();
        TickLevel();
        cancellation.Cancel();
        PumpUntil(() => canceled.IsCompleted);

        Assert.That(canceled.IsCanceled, Is.True);
        Assert.That(authorizationCalls, Is.EqualTo(1));
        AssertLoading(false);
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(traitState.GetAcquiredNodeCount(), Is.Zero);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Idle));
        AssertNotPlaying();

        session.OpenPreview();
        int appliedBeforeRetry = runtime.AppliedCount;
        Task<bool> retry = Begin(_ =>
        {
            authorizationCalls++;
            Assert.That(runtime.AppliedCount - appliedBeforeRetry, Is.Zero);
            AssertLoading(true);
            Authorize();
            return Task.FromResult(true);
        });
        PumpUntil(() => choice.IsChoiceEventOpen);
        ChooseThree(() =>
        {
            Assert.That(authorizationCalls, Is.EqualTo(2));
            AssertLoading(false);
        });
        PumpUntil(() => retry.IsCompleted);
        Assert.That(retry.GetAwaiter().GetResult(), Is.True);
        Assert.That(authorizationCalls, Is.EqualTo(2));
        Assert.That(playingTransitions, Is.EqualTo(1));
        Assert.That(level.CurrentDisplayLevel, Is.EqualTo(3));
        Assert.That(traitState.GetAcquiredNodeCount(), Is.EqualTo(3));
    }

    [Test]
    public void ResetWhileAuthorizationIsPendingRejectsItsLateSuccessWithoutResettingTheNewLobbyAgain()
    {
        TaskCompletionSource<bool> authorization = PendingAuthorization();
        int authorizationCalls = 0;
        Task<bool> preparation = Begin(_ =>
        {
            authorizationCalls++;
            Authorize();
            return authorization.Task;
        });
        PumpUntil(() => authorizationCalls == 1);
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        AssertLoading(true);
        AssertNotPlaying();
        resetter.ResetToLobby();
        int newLobbyVersion = resetter.RuntimeResetVersion;
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(traitState.GetAcquiredNodeCount(), Is.Zero);
        authorization.SetResult(true);
        PumpUntil(() => preparation.IsCompleted);

        Assert.That(preparation.IsCanceled, Is.True);
        Assert.That(resetter.RuntimeResetVersion, Is.EqualTo(newLobbyVersion));
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Idle));
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        AssertLoading(false);
        AssertNotPlaying();
    }

    [Test]
    public void RejectedInitialAuthorizationRollsBackWithoutOpeningAnyChoice()
    {
        int authorizationCalls = 0;
        Task<bool> preparation = Begin(_ =>
        {
            authorizationCalls++;
            AssertLoading(true);
            Assert.That(choice.IsChoiceEventOpen, Is.False);
            return Task.FromResult(false);
        });
        PumpUntil(() => preparation.IsCompleted);

        Assert.That(preparation.GetAwaiter().GetResult(), Is.False);
        Assert.That(authorizationCalls, Is.EqualTo(1));
        Assert.That(runtime.AppliedCount, Is.Zero);
        AssertRolledBack();
    }

    [Test]
    public void FailedInitialAuthorizationReleasesLoadingAndRollsBackWithoutAChoice()
    {
        Task<bool> preparation = Begin(_ =>
        {
            AssertLoading(true);
            return Task.FromException<bool>(new InvalidOperationException("Test authorization failed."));
        });
        PumpUntil(() => preparation.IsCompleted);

        Assert.That(preparation.IsFaulted, Is.True);
        Assert.That(preparation.Exception.GetBaseException(), Is.TypeOf<InvalidOperationException>());
        Assert.That(runtime.AppliedCount, Is.Zero);
        AssertRolledBack();
    }

    [Test]
    public void LocalValidationCanRejectAfterChoicesWithoutAnotherAuthorizationOrLoadingScreen()
    {
        int authorizationCalls = 0;
        int validationCalls = 0;
        Task<bool> preparation = Begin(_ =>
        {
            authorizationCalls++;
            Authorize();
            return Task.FromResult(true);
        }, canBeginRun: () =>
        {
            validationCalls++;
            Assert.That(level.CurrentDisplayLevel, Is.EqualTo(3));
            Assert.That(traitState.GetAcquiredNodeCount(), Is.EqualTo(3));
            AssertLoading(false);
            return false;
        });
        PumpUntil(() => choice.IsChoiceEventOpen);
        ChooseThree(() =>
        {
            Assert.That(authorizationCalls, Is.EqualTo(1));
            Assert.That(validationCalls, Is.Zero);
            AssertLoading(false);
        });
        PumpUntil(() => preparation.IsCompleted);

        Assert.That(preparation.GetAwaiter().GetResult(), Is.False);
        Assert.That(authorizationCalls, Is.EqualTo(1));
        Assert.That(validationCalls, Is.EqualTo(1));
        Assert.That(runtime.AppliedCount, Is.EqualTo(3));
        AssertRolledBack();
    }

    void AssertRolledBack()
    {
        Assert.That(level.CurrentDisplayLevel, Is.Zero);
        Assert.That(traitState.GetAcquiredNodeCount(), Is.Zero);
        Assert.That(session.Phase, Is.EqualTo(BossRunPhase.Idle));
        Assert.That(choice.IsChoiceEventOpen, Is.False);
        AssertLoading(false);
        AssertNotPlaying();
    }

    void AssertLoading(bool active)
    {
        Assert.That(loading.gameObject.activeSelf, Is.EqualTo(active));
        Assert.That(Get<int>(loading, "backendRequestCount"), active ? Is.GreaterThan(0) : Is.Zero);
    }

    Task<bool> Begin(Func<CancellationToken, Task<bool>> authorize, CancellationToken token = default,
        Func<bool> canBeginRun = null)
    {
        Task<bool> task = setup.PrepareAndStartBossRunAsync(session, authorize, token, canBeginRun);
        preparations.Add(task);
        return task;
    }

    void ChooseThree(Action beforeEachChoice)
    {
        for (int i = 0; i < 3; i++)
        {
            beforeEachChoice();
            AssertNotPlaying();
            Choose();
            if (i < 2)
                TickLevel();
        }
    }

    void Choose()
    {
        Assert.That(choice.IsChoiceEventOpen, Is.True);
        Assert.That(upgrades.CurrentCandidates.Count, Is.GreaterThan(0));
        Assert.That(choice.ApplyCandidate(upgrades.CurrentCandidates[0]), Is.True);
    }

    void AssertNotPlaying()
    {
        Assert.That(state.IsPlaying, Is.False);
        Assert.That(Get<bool>(clock, "isRunning"), Is.False);
        Assert.That(playingTransitions, Is.Zero);
        Invoke(clock, "Update");
        Assert.That(clock.ElapsedSeconds, Is.Zero);
        Assert.That(session.Phase, Is.Not.EqualTo(BossRunPhase.Running));
    }

    void Authorize() => Assert.That(session.AuthorizeRun(new BossRunStartResponse
    {
        seasonId = session.SeasonId, contentId = session.Content.ContentId,
        runId = Guid.NewGuid().ToString("D"), serverNow = 1, endsAt = 1000
    }), Is.True);

    TaskCompletionSource<bool> PendingAuthorization()
    {
        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pendingAuthorizations.Add(completion);
        return completion;
    }

    void TickLevel() => Invoke(level, "Update");

    void PumpUntil(Func<bool> completed)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (!completed())
        {
            context.Drain();
            if (elapsed.ElapsedMilliseconds > 3000)
                Assert.Fail("The preparation continuation did not complete on its Unity test thread.");
            Thread.Sleep(1);
        }
        context.Drain();
    }

    T Create<T>() where T : Component
    {
        GameObject root = Track(new GameObject(typeof(T).Name, typeof(RectTransform)));
        root.SetActive(false);
        return root.AddComponent<T>();
    }

    T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    static void Set(object target, string field, object value) => target.GetType().GetField(field, PrivateInstance).SetValue(target, value);
    static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, PrivateInstance).GetValue(target);
    static void Invoke(object target, string method) => target.GetType().GetMethod(method, PrivateInstance).Invoke(target, null);

    sealed class PumpContext : SynchronizationContext
    {
        readonly Queue<Action> pending = new();
        public override void Post(SendOrPostCallback callback, object value)
        {
            lock (pending)
                pending.Enqueue(() => callback(value));
        }

        public void Drain()
        {
            while (true)
            {
                Action action;
                lock (pending)
                {
                    if (pending.Count == 0)
                        return;
                    action = pending.Dequeue();
                }
                action();
            }
        }
    }

    sealed class MemorySkillStore : ISkillProgressDataStore
    {
        readonly UserSkillCollectionData data;
        public MemorySkillStore(UserSkillCollectionData data) => this.data = data;
        public Task<UserSkillCollectionData> LoadAsync(CancellationToken token = default) => Task.FromResult(data);
        public Task SaveAsync(UserSkillCollectionData value, CancellationToken token = default) => Task.CompletedTask;
    }

    sealed class MemoryProfileStore : IUserProfileDataStore
    {
        readonly UserProfileData data;
        public MemoryProfileStore(int level) => data = new UserProfileData { level = level };
        public Task<UserProfileData> LoadAsync(CancellationToken token = default) => Task.FromResult(data);
        public Task SaveAsync(UserProfileData value, CancellationToken token = default) => Task.CompletedTask;
    }

    sealed class MemoryHeroStore : IHeroProgressDataStore
    {
        public Task<UserHeroCollectionData> LoadAsync(CancellationToken token = default) => Task.FromResult(new UserHeroCollectionData());
        public Task SaveAsync(UserHeroCollectionData value, CancellationToken token = default) => Task.CompletedTask;
    }
}
#endif
