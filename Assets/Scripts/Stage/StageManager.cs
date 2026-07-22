using UnityEngine;

[System.Serializable]
public class StageProfileGroup
{
    [SerializeField, Min(1)] private int stageNumber = 1;
    [SerializeField] private StageSpawnProfile[] levelProfiles = new StageSpawnProfile[10];

    public int StageNumber => stageNumber;
    public StageSpawnProfile[] LevelProfiles => levelProfiles;
    public int MaxLevel => levelProfiles != null && levelProfiles.Length > 0 ? levelProfiles.Length : 1;

    public StageSpawnProfile GetProfileByLevel(int stageLevel)
    {
        if (levelProfiles == null || levelProfiles.Length == 0)
        {
            return null;
        }

        int index = Mathf.Clamp(stageLevel, 1, levelProfiles.Length) - 1;
        return levelProfiles[index];
    }

    public StageSpawnProfile GetFirstProfile()
    {
        if (levelProfiles == null)
        {
            return null;
        }

        for (int index = 0; index < levelProfiles.Length; index++)
        {
            if (levelProfiles[index] != null)
            {
                return levelProfiles[index];
            }
        }

        return null;
    }
}

public class StageManager : MonoBehaviour
{
    [SerializeField] private StageScript[] stages;
    [SerializeField] private StageProfileGroup[] stageProfileGroups;
    [SerializeField] private GameObject levelSelectRoot;
    [SerializeField] private SelectLEVEL levelSelectUI;
    [SerializeField] private int firstStageIndex = 0;
    [SerializeField] private BottomFlushMenuControl bottomFlushMenuControl;
    [SerializeField] private int lobbyTabIndex = 2;
    [SerializeField] private GameStartSetupManager gameStartSetupManager;
    [SerializeField] private StageProgressManager stageProgressManager;

    private int currentStageIndex = -1;
    private int currentStageNumber = 1;
    private int currentStageLevel = 1;
    private StageSpawnProfile currentStageProfile;

    public int CurrentStageNumber => currentStageNumber;
    public int CurrentStageLevel => currentStageLevel;
    public StageSpawnProfile CurrentStageProfile => currentStageProfile;

    void Awake()
    {
        InitializeStages();
        HideAllStages();
        CacheLevelSelectUI();
        SetLevelSelectActive(false);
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
        StartSelectedLevel();
    }

    public void BackToLobby()
    {
        currentStageIndex = -1;
        SetLevelSelectActive(false);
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
        currentStageLevel = 1;
        currentStageNumber = stages[currentStageIndex].StageId;
        currentStageProfile = ResolveCurrentProfile();
        currentStageLevel = currentStageProfile != null ? currentStageProfile.StageLevel : 1;
        StartSelectedLevel();
    }

    public void OpenLevelSelect(int stageIndex)
    {
        if (!IsValidStageIndex(stageIndex))
        {
            Debug.LogWarning($"[StageManager] Invalid level select stage index: {stageIndex}.", this);
            return;
        }

        currentStageIndex = stageIndex;
        currentStageLevel = 1;
        currentStageNumber = stages[currentStageIndex].StageId;
        currentStageProfile = ResolveProfileByLevel(currentStageLevel);
        if (currentStageProfile == null)
        {
            Debug.LogWarning($"[StageManager] Stage {currentStageNumber}-{currentStageLevel} profile is missing. Level select will not open.", this);
            SetLevelSelectActive(false);
            return;
        }

        if (!IsStageUnlocked(currentStageProfile))
        {
            Debug.Log($"[StageManager] Stage {currentStageProfile.StageNumber}-{currentStageProfile.StageLevel} is locked.", this);
            ShowStageLockedToast(currentStageProfile);
            SetLevelSelectActive(false);
            return;
        }

        RefreshLevelSelectUI();
        SetLevelSelectActive(true);
    }

    public void SelectLevel(StageSpawnProfile stageProfile)
    {
        if (stageProfile == null)
        {
            Debug.LogWarning("[StageManager] Selected stage profile is missing.", this);
            return;
        }

        currentStageNumber = stageProfile.StageNumber;
        currentStageLevel = stageProfile.StageLevel;
        currentStageProfile = stageProfile;
    }

    public void SelectLevelAndStart(StageSpawnProfile stageProfile)
    {
        SelectLevel(stageProfile);
        StartSelectedLevel();
    }

    public void ShowPreviousLevel()
    {
        ChangeSelectedLevel(-1);
    }

    public void ShowNextLevel()
    {
        ChangeSelectedLevel(1);
    }

    public void StartSelectedLevel()
    {
        if (!IsValidStageIndex(currentStageIndex))
        {
            Debug.LogWarning($"[StageManager] Invalid current stage index: {currentStageIndex}.", this);
            return;
        }

        if (currentStageProfile == null)
        {
            currentStageProfile = ResolveCurrentProfile();
        }

        if (currentStageProfile == null)
        {
            Debug.LogWarning($"[StageManager] Stage {stages[currentStageIndex].StageId} level profile is missing.", this);
            return;
        }

        if (!IsStageUnlocked(currentStageProfile))
        {
            Debug.Log($"[StageManager] Stage {currentStageProfile.StageNumber}-{currentStageProfile.StageLevel} is locked.", this);
            ShowStageLockedToast(currentStageProfile);
            RefreshLevelSelectUI();
            return;
        }

        currentStageNumber = currentStageProfile.StageNumber;
        currentStageLevel = currentStageProfile.StageLevel;
        SetLevelSelectActive(false);

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = FindFirstObjectByType<GameStartSetupManager>();
        }

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = gameObject.AddComponent<GameStartSetupManager>();
        }

        gameStartSetupManager.PrepareAndStartStage(stages[currentStageIndex], currentStageProfile);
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
        currentStageLevel = 1;
        currentStageNumber = stages[currentStageIndex].StageId;
        currentStageProfile = ResolveCurrentProfile();
        currentStageLevel = currentStageProfile != null ? currentStageProfile.StageLevel : 1;
        SetLevelSelectActive(false);

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null)
            {
                continue;
            }

            if (i == currentStageIndex)
            {
                stages[i].Show(CanMoveLeft(), CanMoveRight(), IsStageUnlocked(currentStageProfile));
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

    void RefreshLevelSelectUI()
    {
        CacheLevelSelectUI();
        StageProfileGroup profileGroup = GetCurrentProfileGroup();
        if (levelSelectUI == null)
        {
            return;
        }

        if (currentStageProfile == null && profileGroup != null)
        {
            currentStageProfile = ResolveCurrentProfile();
        }

        levelSelectUI.Initialize(this, currentStageProfile);
    }

    void CacheLevelSelectUI()
    {
        if (levelSelectUI != null)
        {
            return;
        }

        if (levelSelectRoot != null)
        {
            levelSelectUI = levelSelectRoot.GetComponentInChildren<SelectLEVEL>(true);
        }

        if (levelSelectUI == null)
        {
            levelSelectUI = FindFirstObjectByType<SelectLEVEL>(FindObjectsInactive.Include);
        }
    }

    void SetLevelSelectActive(bool isActive)
    {
        if (levelSelectRoot != null)
        {
            levelSelectRoot.SetActive(isActive);
            return;
        }

        if (levelSelectUI != null)
        {
            levelSelectUI.gameObject.SetActive(isActive);
            return;
        }
    }

    void ChangeSelectedLevel(int direction)
    {
        StageProfileGroup profileGroup = GetCurrentProfileGroup();
        if (profileGroup == null)
        {
            Debug.LogWarning($"[StageManager] Stage {currentStageNumber} level profiles are missing.", this);
            return;
        }

        int maxLevel = profileGroup.MaxLevel;
        int nextLevel = Mathf.Clamp(currentStageLevel + direction, 1, maxLevel);
        StageSpawnProfile nextProfile = profileGroup.GetProfileByLevel(nextLevel);
        if (nextProfile == null)
        {
            Debug.LogWarning($"[StageManager] Stage {profileGroup.StageNumber}-{nextLevel} profile is missing.", this);
            return;
        }

        currentStageLevel = nextLevel;
        currentStageProfile = nextProfile;
        currentStageNumber = nextProfile.StageNumber;
        RefreshLevelSelectUI();
    }

    StageSpawnProfile ResolveCurrentProfile()
    {
        StageSpawnProfile profile = ResolveProfileByLevel(currentStageLevel);
        if (profile != null)
        {
            return profile;
        }

        StageProfileGroup profileGroup = GetCurrentProfileGroup();
        if (profileGroup == null)
        {
            return null;
        }

        StageSpawnProfile firstProfile = profileGroup.GetFirstProfile();
        if (firstProfile != null)
        {
            currentStageLevel = firstProfile.StageLevel;
            return firstProfile;
        }

        return null;
    }

    StageSpawnProfile ResolveProfileByLevel(int stageLevel)
    {
        StageProfileGroup profileGroup = GetCurrentProfileGroup();
        if (profileGroup == null)
        {
            return null;
        }

        return profileGroup.GetProfileByLevel(stageLevel);
    }

    StageProfileGroup GetCurrentProfileGroup()
    {
        int stageNumber = IsValidStageIndex(currentStageIndex)
            ? stages[currentStageIndex].StageId
            : currentStageNumber;
        return GetProfileGroup(stageNumber);
    }

    StageProfileGroup GetProfileGroup(int stageNumber)
    {
        if (stageProfileGroups == null)
        {
            return null;
        }

        for (int index = 0; index < stageProfileGroups.Length; index++)
        {
            StageProfileGroup profileGroup = stageProfileGroups[index];
            if (profileGroup != null && profileGroup.StageNumber == stageNumber)
            {
                return profileGroup;
            }
        }

        return null;
    }

    public bool IsStageUnlocked(StageSpawnProfile profile)
    {
        EnsureStageProgressManager();
        return stageProgressManager != null && stageProgressManager.IsStageUnlocked(profile);
    }

    public void ShowStageLockedToast(StageSpawnProfile profile)
    {
        EnsureStageProgressManager();
        if (stageProgressManager == null
            || !stageProgressManager.TryGetFirstMissingUnlockRequirement(profile, out StageUnlockRequirement requirement)
            || requirement == null)
        {
            return;
        }

        ToastMessage toastMessage = ToastMessage.Instance;
        if (toastMessage != null)
        {
            toastMessage.ShowStageLocked(requirement.RequiredStageNumber, requirement.RequiredStageLevel);
        }
    }

    void EnsureStageProgressManager()
    {
        if (stageProgressManager != null)
        {
            return;
        }

        stageProgressManager = FindFirstObjectByType<StageProgressManager>();
        if (stageProgressManager == null)
        {
            GameObject managerObject = new(nameof(StageProgressManager));
            stageProgressManager = managerObject.AddComponent<StageProgressManager>();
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
