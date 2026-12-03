using UnityEngine;
using UnityEngine.UI;

public class PauseController : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameRuntimeResetter runtimeResetter;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private GameObject pauseRoot;
    [SerializeField] private DamageCheck damageCheck;
    [SerializeField] private bool hidePauseRootOnAwake = true;
    [SerializeField] private GameOverUIController lobbyReturn;
    private HorizontalLayoutGroup pauseButtonLayout;

    private void Awake()
    {
        CacheReferences();

        if (hidePauseRootOnAwake && pauseRoot != null)
        {
            pauseRoot.SetActive(false);
        }
    }

    public void PauseGameFromButton()
    {
        CacheReferences();

        if (gameStateManager == null || !gameStateManager.IsPlaying)
        {
            return;
        }

        gameStateManager.PauseGame();
        SetPauseRootActive(true);
        damageCheck?.Refresh();
    }

    public void ResumeGameFromButton()
    {
        CacheReferences();

        if (gameStateManager == null || !gameStateManager.IsPaused)
        {
            return;
        }

        gameStateManager.ResumeGame();
        SetPauseRootActive(false);
    }

    public void TogglePauseFromButton()
    {
        CacheReferences();

        if (gameStateManager == null)
        {
            return;
        }

        if (gameStateManager.IsPaused)
        {
            ResumeGameFromButton();
            return;
        }

        PauseGameFromButton();
    }

    public void HidePauseRoot()
    {
        SetPauseRootActive(false);
    }

    /// <summary>Button callback that settles the current stage through the normal clear flow.</summary>
    public void ClearCurrentStageFromButton()
    {
        if (TestToolsManager.IsReleaseBuild) return;
        if (CombatSessionContext.IsTutorial) return;
        CacheReferences();

        if (gameStateManager == null || (!gameStateManager.IsPaused && !gameStateManager.IsPlaying) || monsterManager == null)
        {
            return;
        }

        if (monsterManager.TryClearCurrentStageImmediately())
        {
            SetPauseRootActive(false);
        }
    }

    public void ReturnToHomeFromConfirm()
    {
        if (CombatSessionContext.IsTutorial)
        { SetPauseRootActive(false); CombatSessionContext.RequestExit(); return; }
        CacheReferences();
        SetPauseRootActive(false);

        StageSpawnProfile stageProfile = monsterManager != null ? monsterManager.CurrentSpawnProfile : null;
        if (stageProfile != null && stageProfile.LocalOnlyResult)
        {
            BossRunSession bossRun = FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include);
            if (bossRun != null)
                bossRun.TryFinishRun();
        }

        if (UsesRemoteStageRun(stageProfile))
        {
            _ = ReturnToHomeAfterRemoteAbandonAsync(stageProfile);
            return;
        }

        if (resultManager != null && stageProfile != null)
        {
            resultManager.ShowSurvivalGiveUpResult(stageProfile);
            return;
        }

        lobbyReturn?.ReturnToLobbyWithoutResult();
    }

    async System.Threading.Tasks.Task ReturnToHomeAfterRemoteAbandonAsync(StageSpawnProfile stageProfile)
    {
        RemoteEconomyCoordinator coordinator = RemoteEconomyCoordinator.GetOrCreate();
        RemoteStageRun activeRun = coordinator.ActiveStageRun;
        if (activeRun == null
            || activeRun.stageNumber != stageProfile.StageNumber
            || activeRun.stageLevel != stageProfile.StageLevel)
        {
            Debug.LogWarning(
                $"[PauseController] The server has no matching active run for Stage {stageProfile.StageNumber}-{stageProfile.StageLevel}; the give-up result was withheld.",
                this);
            SetPauseRootActive(true);
            return;
        }

        try
        {
            RemoteEconomyCommandResult result = await coordinator.AbandonStageRunAsync(activeRun.runId);
            if (!result.IsSuccess)
            {
                Debug.LogWarning(
                    $"[PauseController] The server did not confirm abandoning Stage {stageProfile.StageNumber}-{stageProfile.StageLevel}: {result.ErrorCode ?? "unknown_error"}.",
                    this);
                SetPauseRootActive(true);
                return;
            }
        }
        catch (System.Exception exception)
        {
            // No local reward is granted. Keep the pause UI available so the
            // player can retry rather than presenting an unconfirmed result.
            Debug.LogWarning(
                $"[PauseController] The server abandon request was interrupted for Stage {stageProfile.StageNumber}-{stageProfile.StageLevel}: {exception.Message}",
                this);
            SetPauseRootActive(true);
            return;
        }

        if (resultManager != null)
        {
            resultManager.ShowRemoteGiveUpResultWithoutLocalRewards(stageProfile);
            return;
        }

        lobbyReturn?.ReturnToLobbyWithoutResult();
    }

    static bool UsesRemoteStageRun(StageSpawnProfile stageProfile)
    {
        return RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild
            && stageProfile != null
            && stageProfile.RecordStageClearProgress;
    }

    private void SetPauseRootActive(bool isActive)
    {
        if (pauseRoot != null)
        {
            if (isActive)
            {
                if (pauseButtonLayout == null)
                {
                    Transform buttonLayout = pauseRoot.transform.Find("PauseLayoutRoot/ButtomLayout");
                    if (buttonLayout != null)
                        pauseButtonLayout = buttonLayout.GetComponent<HorizontalLayoutGroup>();
                }

                if (pauseButtonLayout != null)
                {
                    RectOffset padding = pauseButtonLayout.padding;
                    int right = CombatSessionContext.IsTutorial ? 0 : 250;
                    if (padding.right != right)
                        pauseButtonLayout.padding = new RectOffset(padding.left, right, padding.top, padding.bottom);
                }
            }
            pauseRoot.SetActive(isActive);
        }
    }

    private void CacheReferences()
    {
        if (lobbyReturn == null)
            lobbyReturn = FindFirstObjectByType<GameOverUIController>(FindObjectsInactive.Include);
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (runtimeResetter == null)
        {
            runtimeResetter = FindFirstObjectByType<GameRuntimeResetter>();
        }

        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        }

        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>(FindObjectsInactive.Include);
        }

        if (damageCheck == null)
        {
            damageCheck = FindFirstObjectByType<DamageCheck>();
        }
    }
}
