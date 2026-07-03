using System.Collections.Generic;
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
    [SerializeField] private bool resetRuntimeBeforeStart = true;
    [SerializeField] private bool enterPlayModeOnStart = true;

    void Awake()
    {
        CacheReferences();
    }

    public void PrepareAndStartStage(StageScript stage)
    {
        CacheReferences();

        if (!CanPrepare())
        {
            Debug.LogWarning("[GameStartSetupManager] Missing required references for game start setup.", this);
            return;
        }

        if (resetRuntimeBeforeStart)
        {
            gameRuntimeResetter?.ResetForNewGame();
        }

        IReadOnlyList<SkillDefinitionSO> skillDefinitions = skillManager.GetSkillDefinitions();
        UserSkillCollectionData userSkillData = skillProgressManager.EnsureLoaded(skillDefinitions);
        skillManager.ApplyUserProgressOwnership(userSkillData);
        heroManager.ApplySelectedHeroData();
        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        monsterManager?.ApplyStageSpawnProfile(stage != null ? stage.SpawnProfile : null);

        if (enterPlayModeOnStart)
        {
            gameRuntimeResetter?.EnterPlayMode();
        }

        RefreshInGameTopSlider(stage);
        stage?.Hide();
        gameStateManager.StartGame();

        if (stage != null)
        {
            Debug.Log($"[GameStartSetupManager] Prepared and started Stage {stage.StageId}: {stage.StageName}", this);
        }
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
    }

    void RefreshInGameTopSlider(StageScript stage)
    {
        if (inGameTopSlider == null)
        {
            inGameTopSlider = FindFirstObjectByType<InGameTopSlider>();
        }

        if (inGameTopSlider == null)
        {
            return;
        }

        inGameTopSlider.ApplyStage(stage);
        inGameTopSlider.Refresh();
    }
}
