using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public class GameStartSetupManager : MonoBehaviour
{
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter gameRuntimeResetter;
    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private InGameTopSlider inGameTopSlider;
    [SerializeField] private WaveSliderUI waveSliderUI;
    [SerializeField] private StageScript stageVisualRoot;
    [SerializeField] private bool resetRuntimeBeforeStart = true;
    [SerializeField] private bool enterPlayModeOnStart = true;

    bool remoteStageStartInFlight;

    void Awake()
    {
        CacheReferences();
    }

    public void PrepareAndStartStage(StageScript stage)
    {
        PrepareAndStartStage(stage, stage != null ? stage.SpawnProfile : null);
    }

    public void PrepareAndStartStage(StageScript stage, StageSpawnProfile spawnProfile)
    {
        CacheReferences();

        if (!CanPrepare())
        {
            Debug.LogWarning("[GameStartSetupManager] Missing required references for game start setup.", this);
            return;
        }

        if (RequiresRemoteStageRun(spawnProfile))
        {
            if (remoteStageStartInFlight)
            {
                Debug.LogWarning("[GameStartSetupManager] A server stage-start request is already in flight.", this);
                return;
            }

            _ = PrepareAndStartRemoteStageAsync(stage, spawnProfile);
            return;
        }

        PrepareAndStartStageLocal(stage, spawnProfile);
    }

    public bool TryPrepareAndStartLocalStage(StageSpawnProfile spawnProfile)
    {
        CacheReferences();
        if (spawnProfile == null || RequiresRemoteStageRun(spawnProfile)
            || !CanPrepare() || gameRuntimeResetter == null || monsterManager == null)
        {
            Debug.LogWarning("[GameStartSetupManager] Local stage cannot start with the current profile or references.", this);
            return false;
        }

        PrepareAndStartStageLocal(null, spawnProfile);
        return true;
    }

    async Task PrepareAndStartRemoteStageAsync(StageScript stage, StageSpawnProfile spawnProfile)
    {
        remoteStageStartInFlight = true;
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
                return;
            }

            PrepareAndStartStageLocal(stage, spawnProfile);
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "[GameStartSetupManager] The server stage-start request failed. " +
                $"Stage={spawnProfile.StageNumber}-{spawnProfile.StageLevel}, error={exception.Message}",
                this);
        }
        finally
        {
            remoteStageStartInFlight = false;
        }
    }

    void PrepareAndStartStageLocal(StageScript stage, StageSpawnProfile spawnProfile)
    {

        if (resetRuntimeBeforeStart)
        {
            gameRuntimeResetter?.ResetForNewGame();
        }

        IReadOnlyList<SkillDefinitionSO> skillDefinitions = skillManager.GetSkillDefinitions();
        UserSkillCollectionData userSkillData = skillProgressManager.EnsureLoaded(skillDefinitions);
        skillManager.ApplyUserProgressOwnership(userSkillData);
        heroManager.ApplySelectedHeroData();
        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        monsterManager?.ApplyStageSpawnProfile(spawnProfile);
        RefreshStageImage(stage, spawnProfile);
        RefreshWaveSliderUI(spawnProfile);

        if (enterPlayModeOnStart)
        {
            gameRuntimeResetter?.EnterPlayMode();
        }

        RefreshInGameTopSlider(stage, spawnProfile);
        stage?.Hide();
        gameStateManager.StartGame();

        if (stage != null)
        {
            string levelText = spawnProfile != null ? $"-{spawnProfile.StageLevel}" : string.Empty;
            Debug.Log($"[GameStartSetupManager] Prepared and started Stage {stage.StageId}{levelText}", this);
        }
    }

    static bool RequiresRemoteStageRun(StageSpawnProfile spawnProfile)
    {
        return RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild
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
