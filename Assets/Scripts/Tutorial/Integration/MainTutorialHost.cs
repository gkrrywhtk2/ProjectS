using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public sealed class MainTutorialHost : MonoBehaviour, ITutorialHost, ITutorialMonsterEvents
{
    [SerializeField] TutorialSequence sequence;
    [SerializeField] TutorialOverlayView view;
    [SerializeField] TutorialVictoryView victory;
    [SerializeField] GameStateManager gameState;
    [SerializeField] GameRuntimeResetter resetter;
    [SerializeField] MonsterSpawner spawner;
    [SerializeField] MonsterManager monsters;
    [SerializeField] SkillManager skills;
    [SerializeField] SkillTraitUpgradeManager traits;
    [SerializeField] ChoiceSkillManager choices;
    [SerializeField] SkillProgressManager skillProgress;
    [SerializeField] HeroManager hero;
    [SerializeField] HeroStatController heroStats;
    [SerializeField] HeroInGameLevel level;
    [SerializeField] GameTimeManager clock;
    [SerializeField] PlayerAimController aim;
    [SerializeField] AimDragPad aimPad;
    [SerializeField] Box_Health box;
    [SerializeField] WaveSliderUI waveHud;
    [SerializeField] InGameTopSlider topHud;
    [SerializeField] SkillFrame_s_Manager skillHud;
    [SerializeField] Image stageImage;
    [SerializeField] PauseController pause;
    [SerializeField] GameObject pauseExit;
    [SerializeField] GameObject cheatUi;
    [SerializeField] BottomFlushMenuControl menu;
    [SerializeField] GameObject[] hiddenDuringTraining = Array.Empty<GameObject>();

    readonly TutorialExperienceQueue experience = new TutorialExperienceQueue();
    readonly TutorialHintPolicy hints = new TutorialHintPolicy();
    readonly List<TraitUpgradeCandidate> candidates = new List<TraitUpgradeCandidate>(3);
    readonly List<string> appliedChoices = new List<string>(3);
    readonly Dictionary<GameObject, bool> hiddenStates = new Dictionary<GameObject, bool>();
    TutorialDirector director;
    TaskCompletionSource<TutorialCheckpoint> waveCompletion;
    TutorialLaunchRequest request;
    IDisposable modalPause;
    RectTransform choiceTarget;
    string scope;
    int runGeneration, spawnId, nextSpawn, retryCount, previousWave;
    int announcedSpawn = -1;
    int previousAutoAimRevision;
    float waveSeconds, previousSpeed;
    bool active, waitingForFirstPress, previousAutoAim, previousAimAllowed, restoring;
    bool finishImmediatelyRequested, finishNetworkRetryPending;
    event Action ImmediateFinishRequested;
    float previousBoxHealth;
    Sprite previousBackground;
    Vector3 previousBackgroundScale;
    bool previousBackgroundEnabled;
    float sessionStartedAt;
    bool reportedAim, reportedHit, reportedLearned;
    public TutorialModule Module { get; } = new TutorialModule();
    public event Action ExitRequested;
    public bool CanBegin => !active && gameState != null && gameState.IsReady
        && (!StageEntryLoading.IsVisible
            || BackendStartupLoadingView.Current?.IsPreparingMainEntry == true)
        && choices != null && !choices.IsChoiceEventOpen && !PlayerAccountReset.IsBlocking;
    public bool IsAccountCurrent => this != null && !PlayerAccountReset.IsBlocking && (scope == null || scope == CurrentScope());
    public bool IsActive => active;
    public TutorialOverlayView View => view;

    static string CurrentScope() => BackendSession.HandshakeResult?.Bootstrap?.state?.playerId
        ?? (BackendSession.State == BackendSessionState.Bypassed ? "editor-local" : "no-account");

    public void Validate()
    {
        if (sequence == null || view == null || victory == null || gameState == null || resetter == null || spawner == null
            || monsters == null || skills == null || traits == null || choices == null || skillProgress == null
            || hero == null || heroStats == null || level == null || clock == null || aim == null || aimPad == null
            || box == null || waveHud == null || topHud == null || skillHud == null || stageImage == null || pause == null || pauseExit == null || menu == null)
            throw new InvalidOperationException("Main tutorial host bindings are incomplete.");
        sequence.Validate(); view.Validate(); victory.Validate();
        foreach (int skill in new[] { 0, 3, 5, 6 })
            if (skills.FindRuntimeManager(skill) == null || skills.FindSkillDefinition(skill) == null)
                throw new InvalidOperationException("Missing training skill runtime: " + skill);
    }

    public async Task PrepareAsync(TutorialLaunchRequest launch, CancellationToken token)
    {
        Validate();
        finishImmediatelyRequested = finishNetworkRetryPending = false;
        sessionStartedAt = Time.realtimeSinceStartup;
        scope = CurrentScope(); request = launch;
        await LocalizationSettings.InitializationOperation.Task;
        await LocalizationSettings.StringDatabase.GetTableAsync(TutorialText.Table).Task;
        token.ThrowIfCancellationRequested();
        if (!IsAccountCurrent) throw new OperationCanceledException();
        previousAutoAim = aim.AutoAimEnabled; previousAutoAimRevision = aim.UserAutoAimRevision; previousSpeed = clock.CurrentGameSpeed;
        previousBoxHealth = box.MaxHealth; previousAimAllowed = aimPad.InputAllowed;
        previousBackground = stageImage.sprite; previousBackgroundScale = stageImage.rectTransform.localScale;
        previousBackgroundEnabled = stageImage.enabled;
        hiddenStates.Clear();
        foreach (var target in hiddenDuringTraining)
            if (target != null && !hiddenStates.ContainsKey(target)) hiddenStates.Add(target, target.activeSelf);
        CombatSessionContext.Begin(this, launch.Mode);
        runGeneration = CombatSessionContext.Generation;
        active = true;
        view.BindGameState(gameState);
        view.GuidanceDismissed += GuidanceDismissed;
        pauseExit.SetActive(false);
        aim.SetAutoAimEnabled(false); clock.ResetGameSpeed();
        waveHud.BindTutorialProgress();
        stageImage.sprite = sequence.background; stageImage.enabled = true;
        stageImage.rectTransform.localScale = sequence.backgroundScale;
        topHud.BindTutorial(true);
        gameState.StateChanged += GameStateChanged;
        aimPad.PointerPressed += FirstPress;
        aim.ManualAimChanged += ManualAim;
        box.Died += BoxDied;
        choices.CandidateApplied += CandidateApplied;
        choices.ChoiceEventResolved += ChoiceResolved;
        choices.ChoiceTargetReady += ChoiceTarget;
        view.HelpRequested += Help;
        CombatSessionContext.ExitRequested += Exit;
        TutorialAttackEvents.Produced += AttackProduced;
        BackendSession.StateChanged += SessionChanged;
    }

    public void PrepareWave(TutorialDirector waveDirector, TutorialCheckpoint checkpoint)
    {
        restoring = true;
        try
        {
            director = waveDirector;
            if (previousWave == director.Wave) retryCount++; else retryCount = 0;
            previousWave = director.Wave;
            modalPause?.Dispose(); modalPause = null;
            choices.CancelChoiceEvent();
            resetter.ResetCombatRuntime();
            if (!hero.TrySetSelectedHeroId(sequence.trainingHeroId)) throw new InvalidOperationException("Training hero is missing.");
            skills.BeginTrainingLoadout();
            heroStats.ConfigureTrainingStats(true, sequence.attackPower, sequence.attackSpeed);
            TutorialChoicePolicy.Restore(checkpoint.choices, traits);
            level.RestoreTutorialProgress(checkpoint.level, checkpoint.exp);
            level.ConfigureTutorialChoices(OpenChoice);
            appliedChoices.Clear(); appliedChoices.AddRange(checkpoint.choices);
            box.SetMaxHealth(sequence.boxHealth, true);
            experience.Clear(); hints.Reset(); choiceTarget = null;
            waveSeconds = 0; nextSpawn = 0; announcedSpawn = -1;
            resetter.EnterPlayMode();
            skillHud.Refresh();
            foreach (var pair in hiddenStates) if (pair.Key != null) pair.Key.SetActive(false);
            waveHud.Refresh(director.Wave - 1, 5, (director.Wave - 1) / 5f);
            topHud.Refresh();
            waitingForFirstPress = true;
            if (director.Wave == 1) view.ShowGoal(1);
            else view.HideAll();
            reportedAim = reportedHit = reportedLearned = false;
            Record("wave_prepared");
            // Only initial aiming needs an introduction; other waves go straight to the action.
            aimPad.InputAllowed = true;
            SpawnDue();
        }
        finally { restoring = false; }
    }

    public async Task<TutorialCheckpoint> PlayWaveAsync(TutorialDirector waveDirector, CancellationToken token)
    {
        waveCompletion = new TaskCompletionSource<TutorialCheckpoint>();
        using (token.Register(() => waveCompletion?.TrySetCanceled(token)))
        {
            if (finishImmediatelyRequested)
            {
                waveCompletion.TrySetResult(CreateImmediateCompletionCheckpoint(waveDirector.Wave));
            }
            // The first-run entry can remain behind startup preparation after the
            // wave was prepared. If its prompt was dismissed or hidden meanwhile,
            // restore it before allowing the tutorial to enter combat.
            else if (waveDirector.Wave == 1 && !view.WaitingForTap)
            {
                waitingForFirstPress = true;
                view.ShowGoal(1);
            }
            if (!finishImmediatelyRequested && !view.WaitingForTap)
            { waitingForFirstPress = false; gameState.StartPreparedGame(); }
            try { return await waveCompletion.Task; }
            finally { waveCompletion = null; }
        }
    }

    void Update()
    {
#if UNITY_EDITOR
        if (cheatUi != null && Keyboard.current?.equalsKey.wasPressedThisFrame == true)
            cheatUi.SetActive(true);
#endif
        if (!active || restoring || director == null || waveCompletion == null || waveCompletion.Task.IsCompleted) return;
        if (!IsAccountCurrent) { waveCompletion.TrySetCanceled(); return; }
        try
        {
            bool playing = gameState.IsPlaying;
            if (playing)
            {
                waveSeconds += Time.deltaTime;
                SpawnDue();
                if (gameState.IsPlaying) experience.Tick(Time.deltaTime, level);
            }
            // Ready permits adaptive help, while modal/choice/user pauses do not accrue idle time.
            if (hints.Tick(Time.unscaledDeltaTime, director.Learned, view.WaitingForTap || gameState.IsPaused && !choices.IsChoiceEventOpen))
            {
                ShowCurrentHint();
                Record("hint_shown", hints.LastReason);
            }
            if (director.Learned && !reportedLearned)
            {
                if (!view.WaitingForTap) view.StopGesture();
                reportedLearned = true; Record("lesson_completed");
            }
            if (gameState.IsPlaying && director.SpawningComplete && director.LivingCount == 0 && !experience.HasPending
                && !choices.IsChoiceEventOpen && !director.Learned)
                SpawnPracticeTargets();
            if (!view.WaitingForTap && gameState.IsPlaying && director.CanComplete(experience.HasPending, choices.IsChoiceEventOpen || level.IsWaitingForLevelUpChoice, !box.IsDead))
            {
                var completed = new TutorialCheckpoint { completedWave = director.Wave, level = level.CurrentLevel,
                    exp = Mathf.RoundToInt(level.CurrentExp), choices = appliedChoices.ToArray() };
                TutorialCatalog.Validate(completed);
                Record("wave_completed");
                aimPad.InputAllowed = false;
                modalPause = gameState.AcquirePause();
                waveHud.Refresh(director.Wave, 5, director.Wave / 5f);
                waveCompletion.TrySetResult(completed);
            }
        }
        catch (Exception error) { waveCompletion.TrySetException(error); }
    }

    void SpawnDue()
    {
        var spawns = sequence.waves[director.Wave - 1].spawns;
        while (nextSpawn < spawns.Length && spawns[nextSpawn].atSeconds <= waveSeconds)
        {
            var spawn = spawns[nextSpawn];
            if (spawn.waitForPreviousDefeated && director.LivingCount > 0) break;
            if (spawn.explainBossBeforeSpawn && announcedSpawn != nextSpawn)
            {
                announcedSpawn = nextSpawn;
                view.ShowGoal(5);
                Record("hint_shown", "before_boss");
                break;
            }
            Spawn(spawn); nextSpawn++;
            if (spawn.explainBoxDefense)
            {
                view.ShowGesture(4);
                Record("hint_shown", "fast_enemy_spawned");
                break;
            }
        }
        if (nextSpawn == spawns.Length) director.FinishSpawning(director.Generation);
    }
    void Spawn(TutorialSequence.Spawn spawn)
    {
        int id = ++spawnId;
        float ease = retryCount >= 2 ? .7f : 1;
        var context = new TutorialMonsterContext(runGeneration, director.Generation, id, spawn.targetSide,
            spawn.experience, spawn.speed * ease, spawn.attack * ease, this);
        director.Spawned(director.Generation, id);
        var monster = spawner.Spawn(new MonsterSpawnRuntimeStats(spawn.monster, spawn.health, 0, context),
            spawner.GetViewportWorldPosition(spawn.viewport.x, spawn.viewport.y), Quaternion.identity);
        if (monster == null) throw new InvalidOperationException("Training monster could not be spawned.");
    }
    void SpawnPracticeTargets()
    {
        int count = director.Wave == 1 ? 2 : 1;
        for (int i = 0; i < count; i++) Spawn(new TutorialSequence.Spawn
        {
            monster = sequence.practiceMonster, health = 30, speed = .1f, attack = 1,
            viewport = new Vector2(count == 1 ? .5f : i == 0 ? .25f : .75f, .72f),
            targetSide = count == 1 ? 0 : i == 0 ? -1 : 1
        });
    }
    void FirstPress()
    {
        if (!active || !waitingForFirstPress || StartupInputGuard.Current != null || !gameState.IsReady) return;
        waitingForFirstPress = false; gameState.StartPreparedGame(); hints.Input(); Record("first_press");
    }
    void ManualAim(float _) { if (active && gameState.IsPlaying) { director?.ManualAimChanged(); hints.Input();
        if (!reportedAim) { reportedAim = true; Record("first_manual_aim"); } } }
    bool OpenChoice()
    {
        TutorialChoicePolicy.Build(appliedChoices.Count, traits, candidates);
        bool opened = choices.OpenChoice(candidates);
        if (opened) { view.ShowChoice(appliedChoices.Count); view.ShowChoiceHand(choiceTarget); }
        return opened;
    }
    void CandidateApplied(TraitUpgradeCandidate candidate)
    {
        if (!active || restoring) return;
        appliedChoices.Add(TutorialChoicePolicy.Id(candidate));
        director.ChoiceApplied(candidate.SkillId, candidate.IsSkillAcquire);
        hints.Progress(); view.StopGesture();
    }
    void ChoiceResolved(SkillChoiceResolution resolution)
    {
        if (!active || restoring) return;
        choiceTarget = null;
        if (resolution != SkillChoiceResolution.Applied)
        { waveCompletion?.TrySetException(new InvalidOperationException("Training choice was canceled before application.")); return; }
        view.HideAll();
        if (director.Wave == 3) view.ShowGesture(3);
    }
    void ChoiceTarget(RectTransform target) { choiceTarget = target; view.ShowChoiceHand(target); }
    void Help()
    {
        if (!active || director == null) return;
        ShowCurrentHint();
        Record("hint_shown", "requested");
    }
    void ShowCurrentHint()
    {
        // Until a card is acquired, help teaches the available aiming action.
        int wave = director.Wave;
        if (!choices.IsChoiceEventOpen && (wave == 2 && appliedChoices.Count < 1 || wave == 3 && appliedChoices.Count < 2)) wave = 1;
        view.ShowGesture(wave, choices.IsChoiceEventOpen ? choiceTarget : null);
    }
    void BoxDied(Box_Health _) { if (active) { modalPause = gameState.AcquirePause(); waveCompletion?.TrySetResult(null); } }
    void AttackProduced(int generation, int skillId)
    { if (active && generation == runGeneration) director?.AttackProduced(skillId); }
    public void OnTrainingDamage(TutorialMonsterContext context, int skillId, float amount)
    {
        if (!active || context.RunGeneration != runGeneration || director == null) return;
        director.DamageResolved(context.WaveGeneration, context.SpawnId, skillId, amount, context.TargetSide);
        if (!reportedHit && amount > 0) { reportedHit = true; Record("first_hit"); }
        hints.Progress();
    }
    public void OnTrainingDeath(TutorialMonsterContext context)
    {
        if (!active || context.RunGeneration != runGeneration || director == null || context.WaveGeneration != director.Generation) return;
        // Reserve EXP before reducing living count; no completion can overtake the delayed reward.
        experience.Enqueue(context.SpawnId, context.Experience);
        director.DeathResolved(context.WaveGeneration, context.SpawnId);
    }
    void GuidanceDismissed()
    {
        hints.Input(); hints.Progress();
        if (!active || !waitingForFirstPress) return;
        waitingForFirstPress = false;
        gameState.StartPreparedGame();
        Record("dialogue_dismissed");
    }
    void GameStateChanged(GameState state)
    {
        if (!active || restoring || director == null || view.ChangingVisibility || view.WaitingForTap) return;
        if (state == GameState.Paused && !choices.IsChoiceEventOpen) view.HideAll();

    }
    void SessionChanged(BackendSessionState state) { if (active && !IsAccountCurrent) ExitRequested?.Invoke(); }
    void Exit() { ExitRequested?.Invoke(); }

    /// <summary>Completes the remaining tutorial waves through the normal checkpoint flow.</summary>
    public void FinishTutorialImmediately()
    {
        if (!active) return;
        finishImmediatelyRequested = true;
        finishNetworkRetryPending = true;
        ImmediateFinishRequested?.Invoke();
        if (director != null && waveCompletion != null && !waveCompletion.Task.IsCompleted)
            waveCompletion.TrySetResult(CreateImmediateCompletionCheckpoint(director.Wave));
    }

    static TutorialCheckpoint CreateImmediateCompletionCheckpoint(int wave)
    {
        int choiceCount = Mathf.Clamp(wave - 1, 0, 3);
        var checkpoint = new TutorialCheckpoint
        {
            completedWave = wave,
            choices = new string[choiceCount],
            level = TutorialCatalog.CheckpointLevels[wave],
            exp = TutorialCatalog.CheckpointExperience[wave]
        };
        if (choiceCount > 0) checkpoint.choices[0] = TutorialCatalog.FirstChoice;
        if (choiceCount > 1) checkpoint.choices[1] = TutorialCatalog.AcquireChoices[0];
        if (choiceCount > 2) checkpoint.choices[2] = TutorialCatalog.FinalChoices[1];
        TutorialCatalog.Validate(checkpoint);
        return checkpoint;
    }

    public void ShowSaving() { view.ShowModal("saving", null); }
    public async Task WaitForRetryAsync(bool networkFailure, CancellationToken token)
    {
        aimPad.InputAllowed = false;
        if (modalPause == null) modalPause = gameState.AcquirePause();
        if (networkFailure) view.ShowNetworkError(); else view.ShowModal("failed", "retry");
        await WaitForActionAsync(networkFailure, token);
    }
    public async Task ShowCompletedAsync(TutorialMode mode, CancellationToken token)
    {
        if (modalPause == null) modalPause = gameState.AcquirePause();
        view.HideAll();
        try { await victory.PlayAsync(token); }
        finally { victory.Stop(); }
        token.ThrowIfCancellationRequested();
        view.ShowModal(mode == TutorialMode.FirstRun ? "complete" : "complete.replay",
            mode == TutorialMode.FirstRun ? "return.lobby" : "return.menu");
        await WaitForActionAsync(false, token);
    }
    async Task WaitForActionAsync(bool network, CancellationToken token)
    {
        var completion = new TaskCompletionSource<bool>();
        int shownFrame = Time.frameCount;
        void Continue() { if (Time.frameCount > shownFrame) completion.TrySetResult(true); }
        void FinishNow()
        {
            if (!network)
            {
                completion.TrySetResult(true);
                return;
            }
            if (finishNetworkRetryPending)
            {
                finishNetworkRetryPending = false;
                completion.TrySetResult(true);
            }
        }
        if (network) view.NetworkRetried += Continue; else view.Continued += Continue;
        ImmediateFinishRequested += FinishNow;
        if (finishImmediatelyRequested && (!network || finishNetworkRetryPending)) FinishNow();
        try { using (token.Register(() => completion.TrySetCanceled(token))) await completion.Task; }
        finally
        {
            ImmediateFinishRequested -= FinishNow;
            if (network) view.NetworkRetried -= Continue; else view.Continued -= Continue;
        }
    }

    public void Restore(TutorialLaunchRequest launch, TutorialResult result)
    {
        if (!active) return;
        if (gameState == null || resetter == null || view == null || !view.IsAvailable)
        { DetachLifetimeEvents(); active = false; CombatSessionContext.End(this); return; }
        bool sameAccount = IsAccountCurrent;
        Record("session_ended", result.ToString());
        active = false; restoring = true;
        finishImmediatelyRequested = finishNetworkRetryPending = false;
        gameState.StateChanged -= GameStateChanged;
        aimPad.PointerPressed -= FirstPress; aim.ManualAimChanged -= ManualAim; box.Died -= BoxDied;
        choices.CandidateApplied -= CandidateApplied; choices.ChoiceEventResolved -= ChoiceResolved;
        choices.ChoiceTargetReady -= ChoiceTarget; view.HelpRequested -= Help;
        CombatSessionContext.ExitRequested -= Exit; TutorialAttackEvents.Produced -= AttackProduced;
        BackendSession.StateChanged -= SessionChanged;
        view.GuidanceDismissed -= GuidanceDismissed;
        waveCompletion?.TrySetCanceled(); experience.Clear(); victory.Stop(); view.HideAll(); pause.HidePauseRoot();
        level.ConfigureTutorialChoices(null); choices.CancelChoiceEvent();
        modalPause?.Dispose(); modalPause = null;
        resetter.ResetCombatRuntime();
        skills.EndTrainingLoadout(sameAccount);
        CombatSessionContext.EntryPending = launch.Mode == TutorialMode.FirstRun && result != TutorialResult.Completed;
        CombatSessionContext.End(this);
        heroStats.ConfigureTrainingStats(false);
        if (sameAccount)
        {
            var definitions = skills.GetSkillDefinitions();
            skills.ApplyUserProgressOwnership(skillProgress.EnsureLoaded(definitions));
            hero.RestoreAccountHero();
            skillProgress.ApplyUnlockedMilestoneEffects(definitions, skills);
            box.SetMaxHealth(previousBoxHealth, true);
        }
        aim.SetAutoAimEnabled(aim.UserAutoAimRevision == previousAutoAimRevision ? previousAutoAim : aim.UserAutoAimEnabled); aimPad.InputAllowed = previousAimAllowed;
        clock.SetGameSpeed(previousSpeed); gameState.ReadyGame();
        stageImage.sprite = previousBackground; stageImage.rectTransform.localScale = previousBackgroundScale;
        stageImage.enabled = previousBackgroundEnabled;
        foreach (var pair in hiddenStates) if (pair.Key != null) pair.Key.SetActive(pair.Value);
        hiddenStates.Clear(); waveHud.UnbindTutorialProgress(); topHud.BindTutorial(false);
        skillHud.Refresh();
        pauseExit.SetActive(false);
        director = null; previousWave = 0; restoring = false; scope = null;
        if (sameAccount && (launch.Mode == TutorialMode.Replay || result == TutorialResult.Completed))
        {
            CombatSessionContext.EntryPending = false;
            resetter.EnterLobbyMode();
            if (launch.ReturnRoute is TutorialReturnRoute route) route.Restore(menu);
            if (launch.Mode == TutorialMode.FirstRun && result == TutorialResult.Completed) view.ShowLobbyGuide();
        }
    }
    void DetachLifetimeEvents()
    {
        CombatSessionContext.ExitRequested -= Exit; TutorialAttackEvents.Produced -= AttackProduced;
        BackendSession.StateChanged -= SessionChanged;
    }
    void Record(string name, string reason = null) => TutorialTelemetry.Publish(new TutorialTelemetryEvent(
        name, director == null ? "entry" : "wave." + director.Wave, reason, request.Mode, runGeneration,
        Mathf.Max(0, Time.realtimeSinceStartup - sessionStartedAt)));
    void OnDestroy()
    {
        bool wasActive = active; active = false; DetachLifetimeEvents();
        if (wasActive) { waveCompletion?.TrySetCanceled(); ExitRequested?.Invoke(); CombatSessionContext.End(this); }
    }
}

public sealed class TutorialReturnRoute
{
    readonly int tab;
    readonly GameObject panel;
    readonly bool panelActive;
    readonly ScrollRect scroll;
    readonly Vector2 position;
    public TutorialReturnRoute(BottomFlushMenuControl menu, GameObject panel = null, ScrollRect scroll = null)
    { tab = menu.CurrentFocusedIndex; this.panel = panel; panelActive = panel != null && panel.activeSelf;
        this.scroll = scroll; position = scroll != null ? scroll.normalizedPosition : Vector2.zero; }
    public void Restore(BottomFlushMenuControl menu)
    { menu.FocusIcon(tab >= 0 ? tab : 2); if (panel != null) panel.SetActive(panelActive); if (scroll != null) scroll.normalizedPosition = position; }
}
