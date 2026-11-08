#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class ProjectSTutorialValidation
{
    const string Output = "Logs/Tutorial/";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly StringBuilder report = new StringBuilder();
    static bool checkTypography = true;
    static ProjectSTutorialValidation()
    {
        EditorApplication.playModeStateChanged += State;
#if UNITY_INCLUDE_TESTS
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.RegisterCallbacks(new RegressionResults());
        EditorApplication.update += PollPersistenceTests;
#endif
    }
    public static void Regressions()
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool("Tutorial.Regressions", true);
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
            testMode = UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
            testNames = new[] { "HeroInGameLevelBossTests", "BossCombatPreparationTests", "BossDurationCompletionTests", "BossMonsterSpawnTests",
                "SeasonBossHudTests", "BossColliderOverrideTests", "BackendStartupGateTests", "RemoteUserProfileProjectionTests",
                "StageEntryResourceTests", "RewardNotificationTests", "RewardNotificationCombatPerformanceTests" }
        }));
#else
        throw new InvalidOperationException("Enable tests for all assemblies first.");
#endif
    }
#if UNITY_INCLUDE_TESTS
    static void PollPersistenceTests()
    {
        const string request = "Library/TutorialLocalProgressTests.request";
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(request)) return;
        File.Delete(request);
        PersistenceTests();
    }
    [MenuItem("Tools/ProjectS/Tutorial/Run Local Progress Tests")]
    public static void PersistenceTests()
    {
        Directory.CreateDirectory(Output);
        SessionState.SetBool("Tutorial.PersistenceTests", true);
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
            testMode = UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
            testNames = new[] { "TutorialLocalProgressTests", "RemoteUserProfileProjectionTests",
                "BackendStartupGateTests", "RewardNotificationCombatPerformanceTests" }
        }));
    }
    sealed class RegressionResults : UnityEditor.TestTools.TestRunner.Api.ICallbacks
    {
        public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor x) { }
        public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor x) { }
        public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor x) { }
        public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor x)
        {
            if (SessionState.GetBool("Tutorial.PersistenceTests", false))
            {
                SessionState.SetBool("Tutorial.PersistenceTests", false);
                UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(x, Output + "local-progress-tests.xml");
                File.WriteAllText(Output + "local-progress-result.txt", $"Passed {x.PassCount}; failed {x.FailCount}; skipped {x.SkipCount}.");
                return;
            }
            if (!SessionState.GetBool("Tutorial.Regressions", false)) return;
            SessionState.SetBool("Tutorial.Regressions", false);
            UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(x, Output + "regressions.xml");
            File.WriteAllText(Output + "regressions-result.txt", $"Passed {x.PassCount}; failed {x.FailCount}; skipped {x.SkipCount}.");
        }
    }
#endif
    static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Fields).GetValue(owner);
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Fields).SetValue(owner, value);
    static T One<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
    static void Check(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
    static void Pass(string text) { report.AppendLine("PASS " + text); File.WriteAllText(Output + "play-progress.txt", report.ToString()); }
    static Task Frame()
    {
        var tcs = new TaskCompletionSource<bool>(); int frame = Time.frameCount;
        void Tick()
        {
            if (!EditorApplication.isPlaying || Time.frameCount != frame) { EditorApplication.update -= Tick; tcs.TrySetResult(true); }
            else EditorApplication.QueuePlayerLoopUpdate();
        }
        EditorApplication.update += Tick; EditorApplication.QueuePlayerLoopUpdate(); return tcs.Task;
    }
    static async Task Frames(int count) { for (int i = 0; i < count; i++) await Frame(); }
    static async Task<int> PlayerLoopFor(double seconds)
    {
        double until = EditorApplication.timeSinceStartup + seconds; int frames = 0;
        while (EditorApplication.timeSinceStartup < until) { await Frame(); frames++; }
        return frames;
    }
    [MenuItem("Tools/ProjectS/Tutorial/Validate Core")]
    public static async void Core()
    {
        Directory.CreateDirectory(Output);
        try
        {
            var director = new TutorialDirector(); director.BeginWave(1); int gen = director.Generation;
            director.Spawned(gen, 1); director.Spawned(gen, 2); director.FinishSpawning(gen);
            director.DamageResolved(gen, 1, 0, 20, -1);
            Check(!director.Learned, "Automatic attacks cannot teach manual aim.");
            director.ManualAimChanged();
            director.DamageResolved(gen, 1, 0, 20, -1); director.DeathResolved(gen, 1);
            director.DamageResolved(gen, 2, 0, 20, 1); director.DeathResolved(gen, 2);
            Check(director.Learned && director.CanComplete(false, false, true), "Lethal aim hits must complete lesson.");
            Check(!director.CanComplete(true, false, true) && !director.CanComplete(false, true, true)
                && !director.CanComplete(false, false, false), "Pending EXP, choices and death must gate completion.");
            director.BeginWave(2); director.Spawned(director.Generation, 3);
            director.DamageResolved(gen, 3, 0, 1, 0); Check(!director.Learned, "Old wave callbacks must be ignored.");
            director.ChoiceApplied(0, false); director.DamageResolved(director.Generation, 3, 0, 1, 0);
            Check(director.Learned, "Upgrade requires a real post-choice hit.");
            var module = new TutorialModule(); var host = new FakeHost();
            var session = await module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay), host, new VolatileTutorialProgressStore(), default);
            bool busy = false;
            try { await module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay), host, new VolatileTutorialProgressStore(), default); }
            catch (TutorialAdmissionException e) { busy = e.Result == TutorialResult.Busy; }
            Check(busy, "Second launch rejected.");
            Check(await session.RunAsync(default) == TutorialResult.Completed && host.PreparedWaves == 5 && host.Restored == 1 && !module.IsBusy, "Full replay and one restore.");
            var command = new PendingTutorialCommand { operation = "checkpoint", request = new RemoteTutorialCheckpointRequest {
                requestId = Guid.NewGuid().ToString(), runId = "run", expectedRevision = 3, checkpoint = Checkpoint(2) } };
            string path = "Temp/TutorialOutboxValidation/" + Guid.NewGuid().ToString("N");
            var outbox = new TutorialCommandOutbox(path, "test", "a"); outbox.Save(command);
            var loaded = outbox.Load(); Check(loaded.request.expectedRevision == 3 && loaded.request.tutorialId == TutorialCatalog.Id
                && loaded.request.checkpoint.choices[0] == TutorialCatalog.FirstChoice, "Inherited JSON fields survive outbox restart.");
            Check(new TutorialCommandOutbox(path, "test", "b").Load() == null, "Accounts cannot share outbox."); outbox.Clear();
            var retryRemote = new FakeRemote(); var retryOutbox = new TutorialCommandOutbox(path, "test", "a");
            using (var store = new ServerTutorialProgressStore(retryRemote, retryOutbox, Bootstrap(), () => true))
            {
                await store.LoadAsync(default); await store.StartAsync(default);
                for (int wave = 1; wave < TutorialCatalog.WaveCount; wave++) await store.CommitAsync(Checkpoint(wave), default);
                Check(retryRemote.Applied == 0 && retryOutbox.Load() == null, "Intermediate waves must stay in memory.");
                retryRemote.LoseReply = true;
                bool failed = false; try { await store.CommitAsync(Checkpoint(5), default); } catch (TutorialPersistenceException) { failed = true; }
                Check(failed && retryOutbox.Load() != null, "Lost reply keeps durable command.");
                await store.CommitAsync(Checkpoint(5), default);
                Check(retryRemote.Applied == 1 && retryOutbox.Load() == null, "Recovery reuses request ID without completing twice.");
            }
            var resumeRemote = new FakeRemote(2); var resumedHost = new FakeHost();
            var resumed = await module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), resumedHost,
                new ServerTutorialProgressStore(resumeRemote, retryOutbox, Bootstrap(2), () => true), default);
            Check(await resumed.RunAsync(default) == TutorialResult.Completed && resumedHost.FirstWave == 1
                && resumedHost.PreparedWaves == 5 && resumedHost.Saves == 1 && resumeRemote.Applied == 1,
                "First run restarts at wave 1 and reports only the final completion.");
            var changedHost = new FakeHost { ChangeAccountDuringWave = true };
            var changed = await module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay), changedHost, new VolatileTutorialProgressStore(), default);
            Check(await changed.RunAsync(default) == TutorialResult.CanceledByAccountChange
                && changedHost.LastResult == TutorialResult.CanceledByAccountChange && !module.IsBusy, "Account change cancels before checkpoint commit.");
            File.WriteAllText(Output + "core-result.txt", "PASS: actual-hit gates, lethal hit ordering, old generation rejection, pending EXP/choice/death gates, five-wave shared module, double launch, one restore, inherited JSON, account-scoped completion outbox, lost final reply recovery, first-run restart at wave 1, one final server command, account-change cancellation before commit. " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Output + "core-result.txt", e.ToString()); Debug.LogException(e); }
    }
    public static TutorialCheckpoint Checkpoint(int wave) => new TutorialCheckpoint { completedWave = wave,
        level = TutorialCatalog.CheckpointLevels[wave], exp = TutorialCatalog.CheckpointExperience[wave],
        choices = new[] { TutorialCatalog.FirstChoice, "acquire:3", TutorialCatalog.FinalChoices[0] }.Take(Math.Max(0, Math.Min(3, wave - 1))).ToArray() };
    static TutorialProgress Bootstrap(int wave = 0) => new TutorialProgress
    { playerId = "a", eligibleVersion = TutorialCatalog.Version, status = wave > 0 ? "RUNNING" : "NOT_STARTED", checkpoint = Checkpoint(wave) };
    sealed class FakeHost : ITutorialHost
    {
        public int PreparedWaves, Restored, Saves, FirstWave;
        public bool ChangeAccountDuringWave;
        bool current = true;
        public TutorialResult LastResult;
        public bool CanBegin => true;
        public bool IsAccountCurrent => current;
        public Task PrepareAsync(TutorialLaunchRequest r, CancellationToken t) => Task.CompletedTask;
        public void PrepareWave(TutorialDirector d, TutorialCheckpoint c) { if (PreparedWaves == 0) FirstWave = d.Wave; PreparedWaves++; }
        public Task<TutorialCheckpoint> PlayWaveAsync(TutorialDirector d, CancellationToken t)
        { if (ChangeAccountDuringWave) current = false; return Task.FromResult(Checkpoint(d.Wave)); }
        public Task WaitForRetryAsync(bool n, CancellationToken t) => Task.CompletedTask;
        public void ShowSaving() { Saves++; }
        public Task ShowCompletedAsync(TutorialMode m, CancellationToken t) => Task.CompletedTask;
        public void Restore(TutorialLaunchRequest r, TutorialResult x) { Restored++; LastResult = x; }
    }
    sealed class FakeRemote : IRemoteTutorialDataStore
    {
        TutorialProgress state = new TutorialProgress { playerId = "a", eligibleVersion = 1 };
        HashSet<string> receipts = new HashSet<string>();
        public bool LoseReply; public int Applied, Reads, Commands;
        public FakeRemote(int completed = 0)
        { if (completed > 0) { state.status = "RUNNING"; state.runId = "run"; state.revision = completed + 1; state.checkpoint = Checkpoint(completed); } }
        public Task<TutorialProgress> LoadTutorialAsync(CancellationToken t)
        { Reads++; return Task.FromResult(JsonUtility.FromJson<TutorialProgress>(JsonUtility.ToJson(state))); }
        public Task<TutorialProgress> ExecuteTutorialAsync(PendingTutorialCommand c, CancellationToken t)
        {
            Check(c.operation == "complete" && c.request.checkpoint == null, "Only a completion report may reach the server.");
            Commands++;
            if (receipts.Add(c.request.requestId)) { Applied++; state.revision++; state.status = "COMPLETED"; state.checkpoint = new TutorialCheckpoint(); }
            if (LoseReply) { LoseReply = false; throw new IOException("Simulated lost response after commit"); }
            return Task.FromResult(JsonUtility.FromJson<TutorialProgress>(JsonUtility.ToJson(state)));
        }
    }
    [MenuItem("Tools/ProjectS/Tutorial/Validate Main Play Flow")]
    public static void Play() => StartPlay();
    static void StartPlay(bool natural = false, bool preview = false, bool localCompletionOnly = false)
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit play mode first.");
        ProjectSTutorialInstaller.Validate();
        SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".Natural", natural);
        SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".Preview", preview);
        SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".LocalCompletionOnly", localCompletionOnly);
        Directory.CreateDirectory(Output); SessionState.SetBool(TutorialPlayValidationIsolation.Flag, true);
        EditorApplication.isPlaying = true;
    }
    [MenuItem("Tools/ProjectS/Tutorial/Validate Actual Projectile Combat")]
    public static void NaturalPlay()
    { StartPlay(natural: true); }
    [MenuItem("Tools/ProjectS/Tutorial/Validate Local Completion Play Flow")]
    public static void LocalCompletionPlay()
    { StartPlay(localCompletionOnly: true); }
    [MenuItem("Tools/ProjectS/Tutorial/Play Tutorial Preview (Offline)")]
    public static void Preview()
    { StartPlay(preview: true); }
    static async void RunPreview()
    {
        try
        {
            await Frames(30); await One<GameDataSaveManager>().InitializationTask;
            await One<MenuReplayAdapter>().StartReplayAsync(default);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Debug.LogException(e); }
    }
    static void State(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(TutorialPlayValidationIsolation.Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            bool preview = SessionState.GetBool(TutorialPlayValidationIsolation.Flag + ".Preview", false);
            SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".Preview", false);
            if (preview) RunPreview(); else RunPlay();
        }
        if (state == PlayModeStateChange.ExitingPlayMode)
        {
            Set(ProjectSBackendSettings.LoadFromResources(), "enableForInternalTesters", SessionState.GetBool(TutorialPlayValidationIsolation.Flag + ".Backend", true));
            SessionState.SetBool(TutorialPlayValidationIsolation.Flag, false);
        }
    }
    static async void RunPlay()
    {
        ITutorialSession session = null; report.Clear();
        bool wasBackground = Application.runInBackground;
        Application.runInBackground = true;
        bool natural = SessionState.GetBool(TutorialPlayValidationIsolation.Flag + ".Natural", false);
        SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".Natural", false);
        bool localCompletionOnly = SessionState.GetBool(TutorialPlayValidationIsolation.Flag + ".LocalCompletionOnly", false);
        SessionState.SetBool(TutorialPlayValidationIsolation.Flag + ".LocalCompletionOnly", false);
        checkTypography = !localCompletionOnly;
        try
        {
            Pass("Starting isolated Play validation.");
            if (localCompletionOnly) Pass("Scope: local tutorial progression, final completion and lifecycle, with accelerated spawn/damage through production callbacks. Typography/render-fit checks are excluded; use the full Play validation for those.");
            await Frames(30);
            Check(BackendSession.State == BackendSessionState.Bypassed && !ProjectSBackendSettings.LoadFromResources().EnableForInternalTesters, "Validation must be isolated from AWS.");
            await One<GameDataSaveManager>().InitializationTask;
            var host = One<MainTutorialHost>(); host.Validate();
            var game = One<GameStateManager>(); var aim = One<PlayerAimController>(); var pad = One<AimDragPad>();
            var choices = One<ChoiceSkillManager>(); var traits = One<SkillTraitUpgradeManager>();
            var level = One<HeroInGameLevel>(); var view = host.View;
            var skills = Get<SkillManager>(host, "skills"); var hero = Get<HeroManager>(host, "hero");
            var heroData = One<HeroProgressManager>().EnsureLoaded(Get<HeroData[]>(hero, "heroDataSO"));
            var skillData = One<SkillProgressManager>().EnsureLoaded(skills.GetSkillDefinitions());
            string heroBefore = JsonUtility.ToJson(heroData), skillBefore = JsonUtility.ToJson(skillData);
            var currency = One<CurrencyManager>(); int goldBefore = currency.Gold, gemBefore = currency.Gem, energyBefore = currency.NowEnerge;
            var clock = Get<GameTimeManager>(host, "clock");
            if (!localCompletionOnly) await ValidateGameSpeed(host, clock, game);
            bool auto = aim.AutoAimEnabled; float speed = clock.CurrentGameSpeed;
            var firstRunRemote = new FakeRemote();
            var firstRunOutbox = new TutorialCommandOutbox("Temp/TutorialLocalPlayValidation/" + Guid.NewGuid().ToString("N"), "test", "a");
            var store = new ServerTutorialProgressStore(firstRunRemote, firstRunOutbox, Bootstrap(), () => true);
            session = await host.Module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host, store, default);
            ValidateChoicePaths(skills, traits);
            var run = session.RunAsync(default);
            Check(firstRunRemote.Commands == 0 && firstRunRemote.Reads == 0 && firstRunOutbox.Load() == null,
                "First-run preparation must use bootstrap metadata without a server request or intermediate save.");
            Pass("Main references; offline isolated account; first-run preparation without server requests.");
            Check(game.IsPaused && Time.timeScale == 0 && view.WaitingForTap && !aim.AutoAimEnabled, "Prepared tutorial must pause for dialogue acknowledgement.");
            Check(skills.RuntimeSkillSlots.Count(s => s != null && s.IsActive) == 1 && skills.IsSkillActive(0), "First wave uses only Shuriken.");
            int notifications = 0; var rewards = RewardNotificationService.Instance;
            Check(rewards != null, "Main reward service must be present for PlayerLoop validation.");
            Action recalculated = () => notifications++;
            rewards.Changed += recalculated;
            RewardNotificationService.Invalidate();
            Set(rewards, "nextTick", 0d);
            int readyFrames = await PlayerLoopFor(1.1);
            Check(notifications == 0 && Get<bool>(rewards, "dirty"), "Ready tutorial must defer lobby recalculation and preserve dirty state.");
            await CaptureLocales(view, "ready");
            await PlayerLoopFor(4.2);
            Check(view.WaitingForTap && game.IsPaused, "Dialogue must not auto-dismiss after the old four-second timeout.");
            float frozenTime = clock.ElapsedSeconds;
            Vector3 handBefore = Get<RectTransform>(view, "hand").localPosition;
            await PlayerLoopFor(.35);
            Check(clock.ElapsedSeconds == frozenTime && game.IsPaused && view.WaitingForTap, "Dialogue must freeze combat time until tapped.");
            Check(Get<RectTransform>(view, "hand").localPosition != handBefore, "Hand must animate using unscaled time during dialogue.");
            await TapDialogue(view, true);
            Check(game.IsPlaying && !view.WaitingForTap && Time.timeScale == 1.5f, "Fresh dialogue tap starts training at x1.5.");
            using (game.AcquirePause())
            {
                view.ShowGesture(1); await TapDialogue(view);
                Check(game.IsPaused && Time.timeScale == 0, "Dialogue tap must preserve another owner's pause.");
            }
            Check(game.IsPlaying, "Last external pause release restores gameplay.");
            Pass("Dialogue persists beyond four seconds; combat frozen; hand animated; real input tap advances; other pause owners preserved.");
            int playingFrames = await PlayerLoopFor(1.1);
            Check(notifications == 0, "Playing tutorial must defer timed lobby recalculation.");
            int pausedFrames;
            using (game.AcquirePause()) pausedFrames = await PlayerLoopFor(1.1);
            Check(notifications == 0 && Get<bool>(rewards, "dirty"), "Paused tutorial must preserve deferred lobby work.");
            Pass($"Actual PlayerLoop: Ready {readyFrames}, Playing {playingFrames}, Paused {pausedFrames} frames; at least 1.1 seconds each; lobby recalculation 0.");
            aim.SetNormalizedAim(.15f); aim.SetNormalizedAim(.85f);
            int previous = 0, selected = 0, bossBriefings = 0; double deadline = EditorApplication.timeSinceStartup + 300;
            var list = new List<TraitUpgradeCandidate>();
            bool victoryCaptured = false;
            var victory = Get<TutorialVictoryView>(host, "victory");
            while (!run.IsCompleted)
            {
                Check(EditorApplication.timeSinceStartup < deadline, "Main tutorial exceeded validation deadline at wave " + previous);
                Check(!Get<Button>(view, "helpButton").gameObject.activeSelf, "Tutorial_Help must stay hidden throughout combat and choice guidance.");
                var d = Get<TutorialDirector>(host, "director");
                if (d != null && d.Wave != previous)
                {
                    previous = d.Wave; Pass("Entered wave " + previous);
                    Check(firstRunRemote.Commands == 0 && firstRunRemote.Reads == 0 && firstRunOutbox.Load() == null,
                        "Every wave must start locally without a tutorial server request or intermediate save.");
                    Check(d.Wave == 1 || !view.WaitingForTap || Get<string>(view, "dialogueKey") != "wave." + d.Wave,
                        "Later waves must not show advance-preview dialogue.");
                }
                if (view.WaitingForTap && !choices.IsChoiceEventOpen && Get<string>(view, "dialogueKey") != "complete.replay"
                    && Get<string>(view, "dialogueKey") != "complete")
                {
                    Check(game.IsPaused && Time.timeScale == 0, "Every guidance message must own a combat pause.");
                    if (Get<string>(view, "dialogueKey") == "wave.5")
                    {
                        bossBriefings++;
                        Check(d.Wave == 5 && d.LivingCount == 0 && Get<int>(host, "nextSpawn") == 10,
                            "Boss briefing must follow all normal enemies and precede boss spawn.");
                        float before = Get<float>(host, "waveSeconds");
                        await PlayerLoopFor(.5);
                        Check(Get<float>(host, "waveSeconds") == before && d.LivingCount == 0,
                            "Boss must not spawn while its briefing waits for a tap.");
                        await CaptureLocales(view, "before-boss");
                    }
                    await TapDialogue(view); continue;
                }
                if (choices.IsChoiceEventOpen)
                {
                    var actualCards = Get<List<RandomSkillFrame>>(choices, "spawnedFrames");
                    Check(actualCards.Count == 3 && actualCards.All(c => c.gameObject.activeInHierarchy), "Every offered skill card must be visible and clickable.");
                    await Frames(3); await CaptureLocales(view, "choice-" + (selected + 1));
                    Check(!view.WaitingForTap && game.IsPaused && Time.timeScale == 0,
                        "Card guidance must keep combat paused without requiring a dismissal tap.");
                    if (selected == 1)
                    {
                        view.ShowGesture(d.Wave, actualCards[0].transform as RectTransform);
                        await CaptureLocales(view, "choice-hint");
                        Check(!view.WaitingForTap, "Card help must also allow immediate selection.");
                    }
                    var hits = new List<RaycastResult>();
                    foreach (var card in actualCards)
                    {
                        var cardRect = (RectTransform)card.button.transform;
                        var cardCanvas = cardRect.GetComponentInParent<Canvas>().rootCanvas;
                        Vector2 cardPoint = RectTransformUtility.WorldToScreenPoint(
                            cardCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cardCanvas.worldCamera,
                            cardRect.TransformPoint(cardRect.rect.center));
                        hits.Clear();
                        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = cardPoint }, hits);
                        Check(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == card.button,
                            "Every card must receive the first tap through character guidance: " + cardPoint + " hits="
                            + string.Join(", ", hits.Take(4).Select(h => h.gameObject.name)) + " button=" + card.button.name);
                    }
                    var a = game.AcquirePause(); var b = game.AcquirePause();
                    var firstCard = actualCards[0];
                    var firstRect = (RectTransform)firstCard.button.transform;
                    var firstCanvas = firstRect.GetComponentInParent<Canvas>().rootCanvas;
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(
                        firstCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : firstCanvas.worldCamera,
                        firstRect.TransformPoint(firstRect.rect.center));
                    var pointer = new PointerEventData(EventSystem.current) { position = point, button = PointerEventData.InputButton.Left };
                    hits.Clear(); EventSystem.current.RaycastAll(pointer, hits);
                    int appliedBefore = Get<List<string>>(host, "appliedChoices").Count;
                    // Follow the EventSystem raycast target into the actual Button / RandomSkillFrame handler.
                    ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    Check(!choices.IsChoiceEventOpen && Get<List<string>>(host, "appliedChoices").Count == appliedBefore + 1,
                        "One card click must apply exactly one choice and close the choice UI.");
                    Check(!Get<GameObject>(view, "dialogueRoot").activeInHierarchy
                        || Get<string>(view, "dialogueKey") == "hint.skill",
                        "Selection must close its guidance, allowing the new-skill instruction afterward.");
                    selected++;
                    Check(game.IsPaused, "Choice cannot release another owner's pause.");
                    a.Dispose(); Check(game.IsPaused, "Second pause must remain."); b.Dispose();
                    await Frames(2); continue;
                }
                if (game.IsPlaying && d != null)
                {
                    if (natural)
                    {
                        var target = Object.FindObjectsByType<Monster_Health>(FindObjectsSortMode.None)
                            .Where(m => m.TrainingContext != null && !m.IsDead).OrderBy(m => m.transform.position.y).FirstOrDefault();
                        if (target != null) aim.SetAimFromWorldPosition(target.transform.position);
                    }
                    else
                    {
                    // Accelerate the spawn schedule only; damage/death/EXP/choice callbacks use production code.
                    Set(host, "waveSeconds", 100f);
                    foreach (var monster in Object.FindObjectsByType<Monster_Health>(FindObjectsSortMode.None))
                        if (monster.TrainingContext != null && !monster.IsDead)
                            monster.TakeDamage(new DamageContext(d.Wave == 3 && selected >= 2 ? 3 : 0, aim.transform, 1000, 1000, 1000, false, false, 0, 1, true));
                    if (d.Wave == 1) { aim.SetNormalizedAim(.15f); aim.SetNormalizedAim(.85f); }
                    }
                }
                Check(!Get<Box_Health>(host, "box").IsDead, "Box died during validation.");
                if ((await store.LoadAsync(default)).Completed)
                {
                    if (victory.IsPlaying)
                    {
                        Check(game.IsPaused && Time.timeScale == 0 && !Get<GameObject>(view, "dialogueRoot").activeSelf,
                            "Reward-free victory must precede the completion speech while combat stays paused.");
                        if (!victoryCaptured)
                        {
                            await PlayerLoopFor(.75);
                            await CaptureVictoryLocales(victory);
                            victoryCaptured = true;
                        }
                    }
                    else if (view.WaitingForTap)
                    {
                        Check(victoryCaptured, "Victory presentation must run before completion speech.");
                        await Frames(3); await CaptureLocales(view, "completed");
                        Get<Button>(view, "continueButton").onClick.Invoke();
                    }
                }
                await Frame();
            }
            Check(await run == TutorialResult.Completed && selected == 3 && bossBriefings == 1, "Five waves and three real choices must complete."); session = null;
            Check(firstRunRemote.Commands == 1 && firstRunRemote.Applied == 1 && firstRunRemote.Reads == 0 && firstRunOutbox.Load() == null,
                "The real Main playthrough must report completion once, without a confirmation GET.");
            Pass("Actual Main first run: five local waves, no intermediate disk save, one final completion command, zero tutorial GETs.");
            Check(view.WaitingForTap && Get<string>(view, "dialogueKey") == "lobby", "First-run completion must show the lobby guide.");
            await CaptureLocales(view, "lobby"); await TapDialogue(view);
            Check(!CombatSessionContext.IsTutorial && !host.Module.IsBusy && game.IsReady && aim.AutoAimEnabled == auto
                && clock.CurrentGameSpeed == speed, "Normal runtime must restore.");
            await Frames(3);
            Check((localCompletionOnly ? notifications > 0 : notifications == 1) && !Get<bool>(rewards, "dirty"),
                "Lobby return must refresh deferred changes. Count=" + notifications + ", dirty=" + Get<bool>(rewards, "dirty"));
            rewards.Changed -= recalculated;
            Pass(localCompletionOnly ? "Lobby returned and deferred notification dirty state cleared; refresh events=" + notifications
                : "Lobby return recalculated deferred notifications exactly once.");
            Pass("Boss briefing shown exactly once after normal enemies, frozen until tap, then boss combat completes.");
            Pass("All five waves; immediate EXP checkpoints 15/5/5/5/60; three single-click card choices through visible guidance; pause ownership; completed return and settings restored.");
            Check(JsonUtility.ToJson(heroData) == heroBefore && JsonUtility.ToJson(skillData) == skillBefore
                && currency.Gold == goldBefore && currency.Gem == gemBefore && currency.NowEnerge >= energyBefore,
                "Training must not mutate account ownership or spend/grant currency.");
            Pass("Account hero/skill data unchanged; no gold/gem/energy cost or reward.");
            Check(game.IsReady, "Lobby guide tap releases its own pause.");
            session = await host.Module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay), host, new VolatileTutorialProgressStore(), default);
            var cancel = session.RunAsync(default);
            Check(Get<List<int>>(Get<SkillFrame_s_Manager>(host, "skillHud"), "assignedSkillIds").Count(id => id >= 0) == 1,
                "Repeated Ready entry must clear the previous skill icons before input.");
            view.ShowGesture(1); await CaptureLocales(view, "hint"); await TapDialogue(view);
            view.ShowModal("saving", null); await CaptureLocales(view, "saving");
            int networkRetries = 0, unrelatedContinues = 0;
            Action retried = () => networkRetries++; Action continued = () => unrelatedContinues++;
            view.NetworkRetried += retried; view.Continued += continued;
            view.ShowNetworkError(); await CaptureLocales(view, "network");
            await Frames(2); // A fresh input frame is required even when locale captures are outside this test's scope.
            Get<Button>(view, "continueButton").onClick.Invoke();
            Check(networkRetries == 1 && unrelatedContinues == 0, "Character network button must retry saving, not advance gameplay.");
            view.NetworkRetried -= retried; view.Continued -= continued; view.ShowGoal(1);
            await TapDialogue(view);
            Get<Box_Health>(host, "box").TakeDamage(10000);
            await Frames(3); Check(game.IsPaused && Get<string>(view, "dialogueKey") == "failed", "Box failure must show wave retry, not normal results.");
            await CaptureLocales(view, "failed"); Get<Button>(view, "continueButton").onClick.Invoke(); await Frames(3);
            Check(game.IsPaused && view.WaitingForTap && Get<int>(host, "retryCount") == 1 && !Get<Box_Health>(host, "box").IsDead, "Retry must restore this wave and wait for a fresh press.");
            session.Stop();
            Check(await cancel == TutorialResult.ExitedByUser && !host.Module.IsBusy && !CombatSessionContext.IsTutorial, "Repeated replay cancel restores runtime."); session = null;
            Pass(localCompletionOnly ? "Repeat entry, real Box death, wave retry, exit; network retry routes to saving."
                : "Repeat entry, real Box death, wave retry, exit; hint/network/failure UI in ko/en/ja.");
            var resumeRemote = new FakeRemote(2);
            session = await host.Module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host,
                new ServerTutorialProgressStore(resumeRemote, new TutorialCommandOutbox("Temp/TutorialResumeValidation", "test", "a"), Bootstrap(2), () => true), default);
            var resume = session.RunAsync(default); await Frames(3);
            Check(game.IsPaused && view.WaitingForTap && level.CurrentLevel == 1 && level.CurrentExp == 0
                && Get<TutorialDirector>(host, "director").Wave == 1 && resumeRemote.Applied == 0,
                "An abandoned first run must restart at wave 1 with fresh choices and EXP, without a server command.");
            await TapDialogue(view); await Frames(2);
            Check(game.IsPlaying && resumeRemote.Applied == 0, "Restarted first run enters local combat after the introduction.");
            session.Stop(); await resume; session = null; CombatSessionContext.EntryPending = false;
            Get<GameRuntimeResetter>(host, "resetter").EnterLobbyMode();
            var sequence = Get<TutorialSequence>(host, "sequence"); var spawner = Get<MonsterSpawner>(host, "spawner");
            var normal = spawner.Spawn(new MonsterSpawnRuntimeStats(sequence.practiceMonster, sequence.practiceMonster.BaseHealth), Vector3.zero, Quaternion.identity);
            Check(normal.GetComponent<Monster_Health>().TrainingContext == null, "Normal pooled monster must drop training context.");
            normal.SetActive(false);
            Pass("Main first-run restart at wave 1 with fresh trait/EXP and no server command; normal pooled monster context cleared.");
            var menuReplay = One<MenuReplayAdapter>().StartReplayAsync(default); await Frames(5);
            Check(host.IsActive, "Menu adapter must use the same tutorial module.");
            CombatSessionContext.RequestExit();
            Check(await menuReplay == TutorialResult.ExitedByUser && !host.IsActive, "Menu adapter restores its return route on exit.");
            Pass("Menu replay adapter admission, shared module, and exit return.");
            var authoredGraphics = victory.GetComponentsInChildren<Graphic>(true);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                using var celebrationCancel = new CancellationTokenSource();
                var celebration = victory.PlayAsync(celebrationCancel.Token);
                await Frames(3);
                Check(authoredGraphics.SequenceEqual(victory.GetComponentsInChildren<Graphic>(true)),
                    "Repeat victory must reuse every authored visual.");
                celebrationCancel.Cancel(); await Frames(2);
                try { await celebration; throw new InvalidOperationException("Canceled celebration must not complete."); }
                catch (OperationCanceledException) { }
                Check(!victory.IsPlaying && !victory.gameObject.activeSelf,
                    "Canceled victory must close without leaking into the next session.");
            }
            Pass("Victory repeated twice with the same visuals; cancellation hides effects and cancels continuation.");
            File.WriteAllText(Output + (localCompletionOnly ? "local-completion-play-result.txt" : natural ? "natural-play-result.txt" : "play-result.txt"), report + "PASS " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception e) { File.WriteAllText(Output + (localCompletionOnly ? "local-completion-play-result.txt" : natural ? "natural-play-result.txt" : "play-result.txt"), report + e.ToString()); Debug.LogException(e); }
        finally { session?.Dispose(); checkTypography = true; Application.runInBackground = wasBackground; EditorApplication.isPlaying = false; }
    }
    static void ValidateChoicePaths(SkillManager skills, SkillTraitUpgradeManager traits)
    {
        var pool = new List<TraitUpgradeCandidate>();
        var offered = new List<TraitUpgradeCandidate>();
        traits.ResetRuntimeState(); skills.BeginTrainingLoadout();
        TutorialChoicePolicy.BuildPool(0, traits, pool);
        var initial = pool.Select(TutorialChoicePolicy.Id).ToArray();
        Check(initial.Length == 12 && initial.All(id => TutorialCatalog.IsShurikenChoice(id)), "All 12 initial Shuriken nodes must be eligible.");
        var seen = new HashSet<string>();
        var random = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(20261103);
            for (int sample = 0; sample < 100; sample++)
            {
                TutorialChoicePolicy.Build(0, traits, offered);
                Check(offered.Count == 3 && offered.Select(TutorialChoicePolicy.Id).Distinct().Count() == 3, "Three distinct upgrade cards required.");
                foreach (var candidate in offered) seen.Add(TutorialChoicePolicy.Id(candidate));
            }
        }
        finally { UnityEngine.Random.state = random; }
        Check(seen.SetEquals(initial), "Sampling must reach every initial Shuriken upgrade.");
        int paths = 0;
        foreach (string first in initial)
        {
            traits.ResetRuntimeState(); skills.BeginTrainingLoadout();
            TutorialChoicePolicy.Restore(new[] { first }, traits);
            TutorialChoicePolicy.BuildPool(2, traits, pool);
            var finals = pool.Select(TutorialChoicePolicy.Id).ToArray();
            Check(finals.Length == (first == "trait:0:4:1" ? 13 : 11), "Only piercing unlock adds follow-up candidates.");
            foreach (string acquired in TutorialCatalog.AcquireChoices)
                foreach (string final in finals)
                {
                    var checkpoint = Checkpoint(4); checkpoint.choices = new[] { first, acquired, final };
                    TutorialCatalog.Validate(checkpoint);
                    traits.ResetRuntimeState(); skills.BeginTrainingLoadout();
                    TutorialChoicePolicy.Restore(checkpoint.choices, traits);
                    Check(traits.GetSkillTraitUpgradeCount(0) == 2, "Restored choices must apply both exact nodes without rerolling.");
                    paths++;
                }
        }
        traits.ResetRuntimeState(); skills.BeginTrainingLoadout();
        ((ShurikenRuntimeManager)skills.FindRuntimeManager(0)).ResetRuntimeValues();
        SkillDamageRuntimeCache.ResetRuntimeData();
        Pass($"All 12 initial candidates sampled; 3 unique cards; {paths} legal choice paths restored through production managers.");
    }
    static async Task ValidateGameSpeed(MainTutorialHost host, GameTimeManager clock, GameStateManager game)
    {
        var resetter = Get<GameRuntimeResetter>(host, "resetter");
        var button = clock.gameSpeedButton.GetComponent<Button>();
        var label = clock.gameSpeedButton.value;
        resetter.EnterPlayMode(); game.StartPreparedGame(); await Frames(2);
        Check(clock.CurrentGameSpeed == 1.5f && Time.timeScale == 1.5f && label.text == "x 1.5", "Default speed and button must both be x1.5.");
        foreach (float expected in new[] { 2f, 2.5f, 1.5f })
        {
            button.onClick.Invoke(); await Frames(2);
            Check(clock.CurrentGameSpeed == expected && Time.timeScale == expected, "Actual speed button must cycle 1.5/2/2.5 without x10.");
        }
        clock.SetGameSpeed(10); Check(clock.CurrentGameSpeed == 2.5f, "x10 must be rejected with Editor option off.");
        var serialized = new SerializedObject(clock);
        serialized.FindProperty("enableEditor10xSpeed").boolValue = true;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        clock.ResetGameSpeed();
        foreach (float expected in new[] { 2f, 2.5f, 10f, 1.5f })
        {
            button.onClick.Invoke(); await Frames(2);
            Check(clock.CurrentGameSpeed == expected && Time.timeScale == expected, "Editor-enabled button must cycle 1.5/2/2.5/10.");
        }
        var oldLocale = LocalizationSettings.SelectedLocale;
        foreach (string code in new[] { "ko", "en", "ja" })
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            foreach (float speedValue in new[] { 1.5f, 2f, 2.5f, 10f })
            {
                clock.SetGameSpeed(speedValue); await Frames(3); label.ForceMeshUpdate();
                Check(label.text == "x " + speedValue.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                    && !label.isTextOverflowing && !label.isTextTruncated, "Speed text must fit and match after locale change: " + code);
                if (speedValue == 1.5f || speedValue == 2.5f || speedValue == 10f)
                {
                    ScreenCapture.CaptureScreenshot(Output + "speed-" + speedValue + "-" + code + ".png"); await Frames(2);
                }
            }
        }
        LocalizationSettings.SelectedLocale = oldLocale;
        using (game.AcquirePause())
        {
            Check(Time.timeScale == 0f, "Pause must stop x10.");
            serialized.Update(); serialized.FindProperty("enableEditor10xSpeed").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo(); await Frames(2);
            Check(clock.CurrentGameSpeed == 2.5f && label.text == "x 2.5" && Time.timeScale == 0f,
                "Disabling x10 must update button/speed without releasing pause.");
        }
        Check(Time.timeScale == 2.5f, "Resume must restore chosen speed.");
        float elapsed = clock.ElapsedSeconds;
        await PlayerLoopFor(.4);
        Check(clock.ElapsedSeconds > elapsed + .7f, "Actual game clock must advance faster than wall time at x2.5.");
        clock.ResetGameSpeed(); resetter.ResetCombatRuntime(); resetter.EnterLobbyMode(); await Frames(2);
        Check(clock.CurrentGameSpeed == 1.5f && Time.timeScale == 1f, "Lobby must use normal UI time and keep x1.5 default.");
        Pass("Actual speed button: default 1.5, normal 1.5/2/2.5, Editor checkbox 1.5/2/2.5/10; disabling x10, pause/resume, scaled clock, ko/en/ja labels passed.");
    }
    static async Task TapDialogue(TutorialOverlayView view, bool useTouch = false)
    {
        Check(view.WaitingForTap, "Expected a dialogue waiting for input.");
        // Exercise the real press/release path rather than invoking its callback.
        int originalFrame = Get<int>(view, "shownFrame");
        var mouse = useTouch ? null : InputSystem.AddDevice<Mouse>();
        var touchscreen = useTouch ? InputSystem.AddDevice<Touchscreen>() : null;
        try
        {
            await Frames(2);
            Vector2 point = new Vector2(Screen.width * .06f, Screen.height * .5f);
            if (useTouch) InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Began, position = point });
            else InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            await Frames(2);
            Check(view.WaitingForTap, "Pointer down alone must not advance or leak into gameplay.");
            if (useTouch) InputSystem.QueueStateEvent(touchscreen, new TouchState { touchId = 1, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = point });
            else InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            await Frames(2);
            Check(!view.WaitingForTap || Get<int>(view, "shownFrame") != originalFrame, "Pointer release must dismiss the current guidance.");
        }
        finally { if (mouse != null) InputSystem.RemoveDevice(mouse); if (touchscreen != null) InputSystem.RemoveDevice(touchscreen); }
    }
    static async Task CaptureVictoryLocales(TutorialVictoryView victory)
    {
        if (!checkTypography) return;
        var old = LocalizationSettings.SelectedLocale;
        var text = Get<TMP_Text>(victory, "title");
        int visualCount = victory.GetComponentsInChildren<Graphic>(true).Length;
        foreach (string code in new[] { "ko", "en", "ja" })
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            await Frames(3);
            Check(victory.IsPlaying, "Victory must remain visible for the celebration.");
            text.ForceMeshUpdate();
            Check(text.text == TutorialText.Get("victory.title") && !text.isTextOverflowing && !text.isTextTruncated,
                "Tutorial victory title must be localized and fit its ribbon: " + code);
            Check(victory.GetComponentInChildren<ResultManager>(true) == null
                && victory.GetComponentInChildren<ItemFrameData>(true) == null
                && victory.GetComponentInChildren<Button>(true) == null,
                "Tutorial victory must contain no settlement, reward cards or reward buttons.");
            Check(victory.GetComponentsInChildren<Graphic>(true).Length == visualCount,
                "Victory must reuse its authored effects.");
            string pending = Output + "capture-pending.png";
            ScreenCapture.CaptureScreenshot(pending); await Frames(2);
            byte[] png = File.ReadAllBytes(pending);
            int Dim(int offset) => png[offset] << 24 | png[offset + 1] << 16 | png[offset + 2] << 8 | png[offset + 3];
            string folder = Output + Dim(16) + "x" + Dim(20) + "/";
            Directory.CreateDirectory(folder); File.Copy(pending, folder + "victory-" + code + ".png", true); File.Delete(pending);
        }
        LocalizationSettings.SelectedLocale = old;
        Pass("Tutorial victory before completion speech; paused combat; ko/en/ja titles; authored effects; no reward controls.");
    }
    static async Task CaptureLocales(TutorialOverlayView view, string state)
    {
        if (!checkTypography) return;
        var old = LocalizationSettings.SelectedLocale;
        foreach (string code in new[] { "ko", "en", "ja" })
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            await LocalizationSettings.StringDatabase.GetTableAsync(TutorialText.Table).Task;
            await Frames(3);
            Check(Get<GameObject>(view, "dialogueRoot").activeInHierarchy
                && Get<GameObject>(view, "portraitRoot").activeInHierarchy
                && Get<GameObject>(view, "dialogueArrow").activeInHierarchy,
                "Every tutorial message must have a visible character and speech tail: " + state + "/" + code
                + " key=" + Get<string>(view, "dialogueKey") + " waiting=" + view.WaitingForTap
                + " root=" + Get<GameObject>(view, "dialogueRoot").activeSelf + " game=" + One<GameStateManager>().CurrentState);
            var focusDim = Get<Image>(view, "dialogueDim");
            bool choiceOwnsDim = Get<GameObject>(view, "dialogueRoot").transform.parent == Get<Canvas>(view, "choiceCanvas").transform;
            Check(focusDim.gameObject.activeInHierarchy && (!choiceOwnsDim || focusDim.color.a == 0),
                "Character guidance needs one focus dim; card selection owns its existing dim: " + state);
            Check(focusDim.raycastTarget == !choiceOwnsDim,
                "Ordinary speech blocks gameplay; choice guidance must allow direct card clicks: " + state);
            Check(!Get<RectTransform>(view, "gestureBubble").gameObject.activeInHierarchy,
                "Hand guidance must reuse the character dialogue instead of a second bubble.");
            foreach (string field in new[] { "dialogueText", "gestureText", "continueLabel", "helpLabel", "networkTitle", "networkBody", "networkRetryLabel" })
            {
                var text = Get<TMP_Text>(view, field);
                if (!text.gameObject.activeInHierarchy) continue;
                text.ForceMeshUpdate();
                Check(text.textInfo.lineCount <= text.maxVisibleLines, "Tutorial lines hidden by maxVisibleLines: " + state + "/" + code + "/" + field);
                Check(!text.isTextOverflowing && !text.isTextTruncated, "Tutorial text overflow: " + state + "/" + code + "/" + field);
                Check(text.font == UiTypographyTheme.Current.GetFont(text.GetComponent<UiTextStyle>().Role, code), "Wrong localized tutorial font.");
            }
            string pending = Output + "capture-pending.png";
            ScreenCapture.CaptureScreenshot(pending); await Frames(2);
            // Editor Screen dimensions can differ from the Device Simulator's render target.
            byte[] png = File.ReadAllBytes(pending);
            int Dimension(int offset) => png[offset] << 24 | png[offset + 1] << 16 | png[offset + 2] << 8 | png[offset + 3];
            string captureDirectory = Output + Dimension(16) + "x" + Dimension(20) + "/";
            Directory.CreateDirectory(captureDirectory);
            File.Copy(pending, captureDirectory + state + "-" + code + ".png", true);
            File.Delete(pending);
        }
        LocalizationSettings.SelectedLocale = old; await Frames(2);
    }
}
#endif
