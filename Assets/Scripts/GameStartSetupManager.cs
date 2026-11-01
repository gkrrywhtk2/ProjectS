using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Profiling;

public class GameStartSetupManager : MonoBehaviour
{
    static readonly ProfilerMarker PreparationMarker = new("ProjectS.StageEntry.PrepareRuntime");
    static readonly ProfilerMarker ResetMarker = new("ProjectS.StageEntry.ResetRuntime");
    static readonly ProfilerMarker OwnershipMarker = new("ProjectS.StageEntry.ApplyLoadout");
    static readonly ProfilerMarker PlayUiMarker = new("ProjectS.StageEntry.ActivatePlayUI");
    // Match the entry costs in the server battle-start contract.
    const int StageEntryEnergyCost = 5;
    const int DailyDungeonEntryKeyCost = 1;

    [SerializeField] private HeroManager heroManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter gameRuntimeResetter;
    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private InGameTopSlider inGameTopSlider;
    [SerializeField] private WaveSliderUI waveSliderUI;
    [SerializeField] private StageScript stageVisualRoot;
    [SerializeField] private HeroInGameLevel heroInGameLevel;
    [SerializeField] private bool resetRuntimeBeforeStart = true;
    [SerializeField] private bool enterPlayModeOnStart = true;

    CancellationTokenSource stagePreparation;
    CancellationTokenSource bossPreparation;
    StageEntryLoading entryLoading;

    void Awake()
    {
        CacheReferences();
    }

    public void PrepareAndStartStage(StageScript stage)
    {
        PrepareAndStartStage(stage, stage != null ? stage.SpawnProfile : null);
    }

    public async void PrepareAndStartStage(StageScript stage, StageSpawnProfile spawnProfile, Action onEntryAccepted = null)
    {
        if (stagePreparation != null || bossPreparation != null) return;
        if (spawnProfile != null && !PlayerContentGate.CanAccess(spawnProfile))
        {
            PlayerContentGate.ShowLocked(PlayerContentGate.GetContentId(spawnProfile));
            return;
        }
        if (!CheckStageEntryResources(spawnProfile)) return;
        CacheReferences();
        if (!CanPrepare())
        {
            Debug.LogWarning("[GameStartSetupManager] Missing required references for game start setup.", this);
            return;
        }

        bool stageWasVisible = stage != null && stage.gameObject.activeInHierarchy;
        GameState expectedState = gameStateManager.CurrentState;
        GameStateManager stateManager = gameStateManager;
        GameRuntimeResetter resetter = gameRuntimeResetter;
        using var preparation = new CancellationTokenSource();
        stagePreparation = preparation;
        StageEntryLoading loading = null;
        bool preparingRuntime = false;
        bool runtimePrepared = false;
        bool started = false;
        bool committingStart = false;
        ToastMessageMenu? entryCostFailure = null;
        PlayerProgressionClient progression = null;
        bool energyEntry = PlayerProgressionClient.UsesServerProgression && spawnProfile != null
            && PlayerContentGate.GetContentId(spawnProfile) == PlayerContentAccess.MainStage;
        int energyCost = 0;
        int resetVersion = -1;
        Action cancel = () =>
        {
            if (preparingRuntime || committingStart) return;
            preparation.Cancel();
            if (loading != null) loading.Cancel();
        };
        Action<GameState> cancelOnStateChange = state =>
        {
            if (!started && state != expectedState) cancel();
        };
        if (resetter != null) resetter.RuntimeResetting += cancel;
        stateManager.StateChanged += cancelOnStateChange;
        try
        {
            using var transition = RemoteEconomyCoordinator.BeginLoadoutTransition();
            if (energyEntry)
            {
                loading = StageEntryLoading.Create(preparation.Token);
                entryLoading = loading;
            }
            // The transparent entry overlay owns input until the confirmed cost has evaporated.
            using (energyEntry && loading != null ? PlayLoading.SuppressBackendRequestOverlay() : null)
            {
                if (PlayerProgressionClient.UsesServerProgression)
                {
                    progression = PlayerProgressionClient.GetOrCreate();
                    await progression.EnsureInitializedAsync();
                    await progression.AcknowledgePendingReceiptsAsync();
                }
                if (!energyEntry)
                {
                    loading = await StageEntryLoading.BeginAsync(preparation.Token);
                    entryLoading = loading;
                }
                preparation.Token.ThrowIfCancellationRequested();
                using (PlayLoading.BeginBackendRequest())
                {
                    if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                        await RemoteEconomyCoordinator.GetOrCreate().FlushLoadoutSaveAsync();
                    preparation.Token.ThrowIfCancellationRequested();
                    if (this == null || stateManager.CurrentState != expectedState
                        || (stageWasVisible && (stage == null || !stage.gameObject.activeInHierarchy)))
                        return;

                    if (PlayerProgressionClient.UsesServerProgression && spawnProfile != null)
                    {
                        progression = PlayerProgressionClient.GetOrCreate();
                        RemoteBattleRun run = await progression.StartAsync(spawnProfile);
                        if (energyEntry && run.costType == "energy") energyCost = run.costAmount;
                        preparation.Token.ThrowIfCancellationRequested();
                    }

                    if (RequiresRemoteStageRun(spawnProfile)
                        && !await AuthorizeRemoteStageAsync(spawnProfile))
                        return;
                    preparation.Token.ThrowIfCancellationRequested();
                    if (this == null || stateManager.CurrentState != expectedState
                        || (stageWasVisible && (stage == null || !stage.gameObject.activeInHierarchy)))
                        return;
                }
            }

            if (energyEntry && loading != null)
            {
                CurrencyManager currency = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
                await loading.CoverAsync(currency != null ? currency.topbar_Energe : null, energyCost);
            }
            preparation.Token.ThrowIfCancellationRequested();
            if (this == null || stateManager.CurrentState != expectedState
                || (stageWasVisible && (stage == null || !stage.gameObject.activeInHierarchy)))
                return;

            using (PlayLoading.BeginBackendRequest())
            {
                expectedState = GameState.Ready;
                stateManager.ReadyGame();
                resetVersion = resetter != null
                    ? resetter.RuntimeResetVersion + (resetRuntimeBeforeStart ? 1 : 0)
                    : -1;
                runtimePrepared = true;
                preparingRuntime = true;
                try { PrepareStageRuntime(stage, spawnProfile); }
                finally { preparingRuntime = false; }
                if (progression != null)
                {
                    preparation.Token.ThrowIfCancellationRequested();
                    committingStart = true;
                    await progression.BeginAsync();
                }
            }

            // Close the selection only after admission, while the entry cover is still visible.
            onEntryAccepted?.Invoke();
            await PlayLoading.WaitUntilHiddenAsync(preparation.Token);
            if (loading != null) await loading.CompleteAsync(preparation.Token);
            preparation.Token.ThrowIfCancellationRequested();
            if (this == null || !stateManager.IsReady) return;
            expectedState = GameState.Playing;
            stateManager.StartGame();
            started = true;
            FindFirstObjectByType<SelectLevel_DailyDungeon>(FindObjectsInactive.Include)?.gameObject.SetActive(false);

            if (stage != null)
            {
                string levelText = spawnProfile != null ? $"-{spawnProfile.StageLevel}" : string.Empty;
                Debug.Log($"[GameStartSetupManager] Prepared and started Stage {stage.StageId}{levelText}", this);
            }
        }
        catch (OperationCanceledException) { }
        catch (RemotePlayerApiException exception) when (exception.ErrorCode == "NOT_ENOUGH_ENERGY"
            || exception.ErrorCode == "NOT_ENOUGH_DUNGEONKEY")
        {
            entryCostFailure = exception.ErrorCode == "NOT_ENOUGH_ENERGY"
                ? ToastMessageMenu.NotEnoughEnergy : ToastMessageMenu.NotEnoughDungeonKey;
        }
        catch (Exception exception) { Debug.LogWarning("[Stage] Start failed: " + exception.Message, this); }
        finally
        {
            if (!started && progression != null)
            {
                try { await progression.CancelPreparationAsync(); }
                catch (Exception exception) { Debug.LogWarning("[Stage] Entry recovery is pending: " + exception.Message); }
            }
            if (resetter != null) resetter.RuntimeResetting -= cancel;
            if (stateManager != null) stateManager.StateChanged -= cancelOnStateChange;
            if (loading != null) loading.Cancel();
            if (entryLoading == loading) entryLoading = null;
            stagePreparation = null;
            if (!started && runtimePrepared && this != null && resetter != null
                && resetter.RuntimeResetVersion == resetVersion)
                resetter.ResetToLobby();
            if (entryCostFailure.HasValue)
                ToastMessage.Instance?.Show(entryCostFailure.Value, ToastMessageColorType.Red);
        }
    }

    static bool CheckStageEntryResources(StageSpawnProfile profile)
    {
        if (!PlayerProgressionClient.UsesServerProgression || profile == null) return true;

        CurrencyManager currency = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        // Without a projected balance, let the server decide. This check never spends resources.
        if (currency == null) return true;
        string contentId = PlayerContentGate.GetContentId(profile);
        if (contentId == PlayerContentAccess.MainStage && currency.NowEnerge < StageEntryEnergyCost)
        {
            ToastMessage.Instance?.ShowNotEnoughEnergy();
            return false;
        }
        if ((contentId == PlayerContentAccess.DailyGold || contentId == PlayerContentAccess.DailyGem)
            && currency.DungeonKey < DailyDungeonEntryKeyCost)
        {
            ToastMessage.Instance?.ShowNotEnoughDungeonKey();
            return false;
        }
        return true;
    }

    public bool TryPrepareAndStartLocalStage(StageSpawnProfile spawnProfile)
    {
        CacheReferences();
        if (stagePreparation != null || bossPreparation != null
            || spawnProfile == null || RequiresRemoteStageRun(spawnProfile)
            || !CanPrepare() || gameRuntimeResetter == null || monsterManager == null)
        {
            Debug.LogWarning("[GameStartSetupManager] Local stage cannot start with the current profile or references.", this);
            return false;
        }

        // True means entry was accepted; combat starts after loading completes.
        PrepareAndStartStage(null, spawnProfile);
        return true;
    }

    public async Task<bool> PrepareAndStartBossRunAsync(BossRunSession session,
        Func<CancellationToken, Task<bool>> authorizeRun, CancellationToken cancellationToken = default,
        Func<bool> canBeginRun = null)
    {
        CacheReferences();
        if (!PlayerContentGate.CanAccess(PlayerContentAccess.SeasonBoss))
        {
            PlayerContentGate.ShowLocked(PlayerContentAccess.SeasonBoss);
            return false;
        }
        if (stagePreparation != null || bossPreparation != null || session == null || authorizeRun == null
            || !CanPrepare() || gameRuntimeResetter == null || monsterManager == null
            || heroInGameLevel == null || !session.TryPrepareRun())
            return false;

        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bossPreparation = preparation;
        GameRuntimeResetter resetter = gameRuntimeResetter;
        StageEntryLoading loading = null;
        int resetVersion = -1;
        bool started = false;
        bool preparingRuntime = false;
        PlayerProgressionClient progression = null;
        Action cancel = () =>
        {
            if (preparingRuntime) return;
            preparation.Cancel();
            if (loading != null) loading.Cancel();
        };
        Action<GameState> cancelOnTerminalState = state =>
        {
            if (state == GameState.Clear || state == GameState.GameOver)
                cancel();
        };
        resetter.RuntimeResetting += cancel;
        gameStateManager.StateChanged += cancelOnTerminalState;
        try
        {
            if (PlayerProgressionClient.UsesServerProgression)
            {
                progression = PlayerProgressionClient.GetOrCreate();
                await progression.EnsureInitializedAsync();
                await progression.AcknowledgePendingReceiptsAsync();
            }
            loading = await StageEntryLoading.BeginAsync(preparation.Token);
            entryLoading = loading;
            // Keep the entire entry preparation under one loading screen.
            // Complete server work before presenting the first skill choice.
            using (PlayLoading.BeginBackendRequest())
            {
                preparation.Token.ThrowIfCancellationRequested();
                gameStateManager.ReadyGame();
                // This enters the play UI and disables the lobby controller.
                // Obtain the ticket afterwards, because closing that preview
                // clears any authorization left from the lobby.
                resetVersion = resetter.RuntimeResetVersion + 1;
                preparingRuntime = true;
                try { PrepareStageRuntime(null, session.Content.CombatProfile, true); }
                finally { preparingRuntime = false; }
                if (session == null || session.Phase != BossRunPhase.Preparing || !gameStateManager.IsReady)
                    return false;
                if (!await authorizeRun(preparation.Token))
                    return false;
                if (PlayerProgressionClient.UsesServerProgression)
                {
                    progression = PlayerProgressionClient.GetOrCreate();
                    await progression.StartAsync(session.Content.CombatProfile, session);
                    preparation.Token.ThrowIfCancellationRequested();
                    // A start response projects account ownership, not battle
                    // activity. Restore this hero's signature before choices.
                    heroManager.ApplySelectedHeroData();
                    skillProgressManager.ApplyUnlockedMilestoneEffects(skillManager.GetSkillDefinitions(), skillManager);
                    await progression.BeginAsync();
                }
                preparation.Token.ThrowIfCancellationRequested();
                if (session == null || session.Phase != BossRunPhase.Preparing || !gameStateManager.IsReady)
                    return false;
            }

            await PlayLoading.WaitUntilHiddenAsync(preparation.Token);
            if (session == null || session.Phase != BossRunPhase.Preparing || !gameStateManager.IsReady)
                return false;
            if (loading != null) await loading.CompleteAsync(preparation.Token);
            preparation.Token.ThrowIfCancellationRequested();
            if (session == null || session.Phase != BossRunPhase.Preparing || !gameStateManager.IsReady)
                return false;
            heroInGameLevel.ConfigureBossProgression(true);
            bool choicesCompleted = await heroInGameLevel.GrantStartingLevelUpsAsync(session.Content.StartingLevelUps, preparation.Token);
            preparation.Token.ThrowIfCancellationRequested();
            if (!choicesCompleted)
                return false;

            // Validate the prepared ticket locally. No request or loading
            // interrupts the transition from the final choice into combat.
            if (session == null || session.Phase != BossRunPhase.Preparing || !gameStateManager.IsReady
                || (canBeginRun != null && !canBeginRun())
                || !session.TryBeginRun())
                return false;

            gameStateManager.StartPreparedGame();
            started = true;
            return true;
        }
        finally
        {
            if (resetter != null)
                resetter.RuntimeResetting -= cancel;
            if (gameStateManager != null)
                gameStateManager.StateChanged -= cancelOnTerminalState;
            if (loading != null) loading.Cancel();
            if (entryLoading == loading) entryLoading = null;
            bossPreparation = null;
            if (!started)
            {
                if (progression != null)
                {
                    try { await progression.CancelPreparationAsync(); }
                    catch (Exception exception) { Debug.LogWarning("[Boss] Entry recovery is pending: " + exception.Message); }
                }
                if (session != null)
                    session.ResetToIdle();
                if (this != null && resetter != null && resetVersion >= 0 && resetter.RuntimeResetVersion == resetVersion)
                    resetter.ResetToLobby();
            }
        }
    }

    void OnDestroy()
    {
        stagePreparation?.Cancel();
        bossPreparation?.Cancel();
        if (entryLoading != null) entryLoading.Cancel();
    }

    async Task<bool> AuthorizeRemoteStageAsync(StageSpawnProfile spawnProfile)
    {
        try
        {
            RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate().StartStageRunAsync(
                spawnProfile.StageNumber,
                spawnProfile.StageLevel);
            if (!result.IsSuccess
                || result.ActiveStageRun == null
                || result.ActiveStageRun.stageNumber != spawnProfile.StageNumber
                || result.ActiveStageRun.stageLevel != spawnProfile.StageLevel)
            {
                Debug.LogWarning(
                    "[GameStartSetupManager] The server did not authorize this stage run. " +
                    $"Stage={spawnProfile.StageNumber}-{spawnProfile.StageLevel}, error={result.ErrorCode ?? "missing_run"}.",
                    this);
                return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "[GameStartSetupManager] The server stage-start request failed. " +
                $"Stage={spawnProfile.StageNumber}-{spawnProfile.StageLevel}, error={exception.Message}",
                this);
            return false;
        }
    }

    void PrepareStageRuntime(StageScript stage, StageSpawnProfile spawnProfile, bool prepareBoss = false)
    {
        using var scope = PreparationMarker.Auto();
        using (ResetMarker.Auto())
        {
            if (prepareBoss) gameRuntimeResetter.ResetForBossPreparation();
            else if (resetRuntimeBeforeStart) gameRuntimeResetter?.ResetForNewGame();
        }

        using (OwnershipMarker.Auto())
        {
            IReadOnlyList<SkillDefinitionSO> skillDefinitions = skillManager.GetSkillDefinitions();
            UserSkillCollectionData userSkillData = skillProgressManager.EnsureLoaded(skillDefinitions);
            skillManager.ApplyUserProgressOwnership(userSkillData);
            heroManager.ApplySelectedHeroData();
            skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        }
        monsterManager?.ApplyStageSpawnProfile(spawnProfile);
        RefreshStageImage(stage, spawnProfile);
        RefreshWaveSliderUI(spawnProfile);

        if (enterPlayModeOnStart)
        {
            using (PlayUiMarker.Auto()) gameRuntimeResetter?.EnterPlayMode();
        }

        RefreshInGameTopSlider(stage, spawnProfile);
        stage?.Hide();
    }

    static bool RequiresRemoteStageRun(StageSpawnProfile spawnProfile)
    {
        return !PlayerProgressionClient.UsesServerProgression
            && RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild
            && spawnProfile != null
            && spawnProfile.RecordStageClearProgress;
    }

    bool CanPrepare()
    {
        return heroManager != null
            && skillManager != null
            && skillProgressManager != null
            && gameStateManager != null;
    }

    void CacheReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (gameRuntimeResetter == null)
        {
            gameRuntimeResetter = FindFirstObjectByType<GameRuntimeResetter>();
        }

        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>();
        }

        if (inGameTopSlider == null)
        {
            inGameTopSlider = FindFirstObjectByType<InGameTopSlider>();
        }

        if (waveSliderUI == null)
        {
            waveSliderUI = FindFirstObjectByType<WaveSliderUI>(FindObjectsInactive.Include);
        }

        if (stageVisualRoot == null)
        {
            stageVisualRoot = FindFirstObjectByType<StageScript>(FindObjectsInactive.Include);
        }

        if (heroInGameLevel == null)
            heroInGameLevel = FindFirstObjectByType<HeroInGameLevel>(FindObjectsInactive.Include);
    }

    void RefreshStageImage(StageScript stage, StageSpawnProfile spawnProfile)
    {
        StageScript targetStage = stage != null ? stage : stageVisualRoot;
        if (targetStage == null)
        {
            targetStage = FindFirstObjectByType<StageScript>(FindObjectsInactive.Include);
            stageVisualRoot = targetStage;
        }

        targetStage?.ApplyStageProfileVisual(spawnProfile);
    }

    void RefreshInGameTopSlider(StageScript stage, StageSpawnProfile spawnProfile)
    {
        if (inGameTopSlider == null)
        {
            inGameTopSlider = FindFirstObjectByType<InGameTopSlider>();
        }

        if (inGameTopSlider == null)
        {
            return;
        }

        inGameTopSlider.ApplyStage(stage, spawnProfile);
        inGameTopSlider.Refresh();
    }

    void RefreshWaveSliderUI(StageSpawnProfile spawnProfile)
    {
        if (waveSliderUI == null)
        {
            waveSliderUI = FindFirstObjectByType<WaveSliderUI>(FindObjectsInactive.Include);
        }

        if (waveSliderUI == null)
        {
            return;
        }

        waveSliderUI.ApplyStage(spawnProfile);
    }
}
