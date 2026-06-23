using UnityEngine;

public class StageManager : MonoBehaviour
{
    [SerializeField] private StageScript[] stages;
    [SerializeField] private int firstStageIndex = 0;
    [SerializeField] private BottomFlushMenuControl bottomFlushMenuControl;
    [SerializeField] private int lobbyTabIndex = 2;
    [SerializeField] private GameStartSetupManager gameStartSetupManager;

    private int currentStageIndex = -1;

    void Awake()
    {
        InitializeStages();
        HideAllStages();
    }

    // Home UI button entry point.
    public void StageButton()
    {
        ShowStage(firstStageIndex);
    }

    public void ShowPreviousStage()
    {
        ShowStage(currentStageIndex - 1);
    }

    public void ShowNextStage()
    {
        ShowStage(currentStageIndex + 1);
    }

    public void StartCurrentStage()
    {
        StartStage(currentStageIndex);
    }

    public void BackToLobby()
    {
        currentStageIndex = -1;
        HideAllStages();
        PlayLoading.PrepareForNextLoading();
        FocusLobbyTab();
    }

    public void StartStage(int stageIndex)
    {
        if (!IsValidStageIndex(stageIndex))
        {
            Debug.LogWarning($"[StageManager] Invalid start stage index: {stageIndex}.", this);
            return;
        }

        currentStageIndex = stageIndex;
        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = FindFirstObjectByType<GameStartSetupManager>();
        }

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = gameObject.AddComponent<GameStartSetupManager>();
        }

        gameStartSetupManager.PrepareAndStartStage(stages[currentStageIndex]);
    }

    public void StartStageById(int stageId)
    {
        if (TryFindStageIndexById(stageId, out int stageIndex))
        {
            StartStage(stageIndex);
            return;
        }

        Debug.LogWarning($"[StageManager] Invalid start stage id: {stageId}.", this);
    }

    public void ShowStage(int stageIndex)
    {
        if (!IsValidStageIndex(stageIndex))
        {
            Debug.LogWarning($"[StageManager] Invalid stage index: {stageIndex}.", this);
            return;
        }

        currentStageIndex = stageIndex;

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null)
            {
                continue;
            }

            if (i == currentStageIndex)
            {
                stages[i].Show(CanMoveLeft(), CanMoveRight());
            }
            else
            {
                stages[i].Hide();
            }
        }
    }

    public void ShowStageById(int stageId)
    {
        if (TryFindStageIndexById(stageId, out int stageIndex))
        {
            ShowStage(stageIndex);
            return;
        }

        Debug.LogWarning($"[StageManager] Invalid stage id: {stageId}.", this);
    }

    void InitializeStages()
    {
        if (stages == null)
        {
            return;
        }

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] != null)
            {
                stages[i].Initialize(this, i);
            }
        }
    }

    void HideAllStages()
    {
        if (stages == null)
        {
            return;
        }

        foreach (StageScript stage in stages)
        {
            if (stage != null)
            {
                stage.Hide();
            }
        }
    }

    void FocusLobbyTab()
    {
        if (bottomFlushMenuControl == null)
        {
            bottomFlushMenuControl = FindFirstObjectByType<BottomFlushMenuControl>();
        }

        if (bottomFlushMenuControl == null)
        {
            Debug.LogWarning("[StageManager] BottomFlushMenuControl reference is missing.", this);
            return;
        }

        bottomFlushMenuControl.FocusIcon(lobbyTabIndex);
    }

    bool CanMoveLeft()
    {
        return currentStageIndex > 0;
    }

    bool CanMoveRight()
    {
        return stages != null && currentStageIndex < stages.Length - 1;
    }

    bool IsValidStageIndex(int stageIndex)
    {
        return stages != null
            && stageIndex >= 0
            && stageIndex < stages.Length
            && stages[stageIndex] != null;
    }

    bool TryFindStageIndexById(int stageId, out int stageIndex)
    {
        stageIndex = -1;

        if (stages == null)
        {
            return false;
        }

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] != null && stages[i].StageId == stageId)
            {
                stageIndex = i;
                return true;
            }
        }

        return false;
    }
}
