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

    /// <summary>Lowest and highest positive recommended combat power among this stage's levels.</summary>
    public bool TryGetRecommendedCombatPowerRange(out int min, out int max)
    {
        min = 0;
        max = 0;
        if (levelProfiles == null)
        {
            return false;
        }

        foreach (StageSpawnProfile levelProfile in levelProfiles)
        {
            int power = levelProfile != null ? levelProfile.RecommendedCombatPower : 0;
            if (power <= 0)
            {
                continue;
            }

            min = max == 0 ? power : Mathf.Min(min, power);
            max = Mathf.Max(max, power);
        }

        return max > 0;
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
    [SerializeField] private StageScript stageRoot;
    [SerializeField] private StageScript[] stages;
    [SerializeField] private StageProfileGroup[] stageProfileGroups;
    [SerializeField] private GameObject levelSelectRoot;
    [SerializeField] private SelectLEVEL levelSelectUI;
    [SerializeField] private int firstStageIndex = 0;
    [SerializeField] private BottomFlushMenuControl bottomFlushMenuControl;
    [SerializeField] private int lobbyTabIndex = 2;
    [SerializeField] private GameStartSetupManager gameStartSetupManager;
    [SerializeField] private StageProgressManager stageProgressManager;

    // Daily dungeons use stage numbers from 101 and never pick the lobby theme.
    const int StoryStageNumberLimit = 100;

    private int currentStageIndex = -1;
    private int currentStageNumber = 1;
    private int currentStageLevel = 1;
    private StageSpawnProfile currentStageProfile;

    public StageScript StageOverview => stageRoot;
    public SelectLEVEL LevelSelection => levelSelectUI;
    public System.Collections.Generic.IReadOnlyList<StageProfileGroup> ProfileGroups => stageProfileGroups;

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
        ShowStage(ResolveEntryStageIndex());
    }

    // Opens the theme of the furthest cleared story stage; falls back to the first stage.
    int ResolveEntryStageIndex()
    {
        EnsureStageProgressManager();
        if (stageProgressManager != null
            && stageProgressManager.TryGetLatestClearedStageNumber(StoryStageNumberLimit, out int clearedStageNumber)
            && TryFindStageIndexById(clearedStageNumber, out int clearedStageIndex))
        {
            return clearedStageIndex;
        }

        return firstStageIndex;
    }

    public void ShowPreviousStage()
    {
        if (TryGetAdjacentStageIndex(-1, out int stageIndex))
        {
            ShowStage(stageIndex);
        }
    }

    public void ShowNextStage()
    {
        if (TryGetAdjacentStageIndex(1, out int stageIndex))
        {
            ShowStage(stageIndex);
        }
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
        currentStageNumber = GetStageNumberByIndex(currentStageIndex);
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
        currentStageNumber = GetStageNumberByIndex(currentStageIndex);
        currentStageProfile = ResolveCurrentProfile();
        currentStageLevel = currentStageProfile != null ? currentStageProfile.StageLevel : 1;
        currentStageNumber = currentStageProfile != null ? currentStageProfile.StageNumber : currentStageNumber;
        RefreshCurrentStageImage();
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
        RefreshCurrentStageImage();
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
            Debug.LogWarning($"[StageManager] Stage {GetStageNumberByIndex(currentStageIndex)} level profile is missing.", this);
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
        StageScript stageScript = GetStageScriptByIndex(currentStageIndex);
        stageScript?.ApplyStageIndex(currentStageIndex);

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = FindFirstObjectByType<GameStartSetupManager>();
        }

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = gameObject.AddComponent<GameStartSetupManager>();
        }

        gameStartSetupManager.PrepareAndStartStage(stageScript, currentStageProfile,
            () => { if (this != null) SetLevelSelectActive(false); });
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
        currentStageNumber = GetStageNumberByIndex(currentStageIndex);
        currentStageProfile = ResolveCurrentProfile();
        currentStageLevel = currentStageProfile != null ? currentStageProfile.StageLevel : 1;
        SetLevelSelectActive(false);
        RefreshCurrentStageImage();

        if (IsSingleRootStageMode())
        {
            StageScript root = GetStageRoot();
            if (root == null)
            {
                Debug.LogWarning("[StageManager] Stage root is missing.", this);
                return;
            }

            root.ApplyStageIndex(currentStageIndex);
            root.ApplyStageProfileVisual(currentStageProfile);
            root.Show(CanMoveLeft(), CanMoveRight(), CanStartCurrentStage());
            return;
        }

        if (stages == null)
        {
            Debug.LogWarning("[StageManager] Stage array is missing.", this);
            return;
        }

        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] == null)
            {
                continue;
            }

            if (i == currentStageIndex)
            {
                stages[i].ApplyStageIndex(currentStageIndex);
                stages[i].ApplyStageProfileVisual(currentStageProfile);
                stages[i].Show(CanMoveLeft(), CanMoveRight(), CanStartCurrentStage());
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
        CacheStageRoot();

        if (stages == null)
        {
            if (stageRoot != null)
            {
                stageRoot.Initialize(this, 0);
            }

            return;
        }

        bool initializedAnyStage = false;
        for (int i = 0; i < stages.Length; i++)
        {
            if (stages[i] != null)
            {
                stages[i].Initialize(this, i);
                initializedAnyStage = true;
            }
        }

        if (!initializedAnyStage && stageRoot != null)
        {
            stageRoot.Initialize(this, 0);
        }
    }

    void HideAllStages()
    {
        if (IsSingleRootStageMode())
        {
            StageScript root = GetStageRoot();
            if (root != null)
            {
                root.Hide();
            }

            return;
        }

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
        RefreshCurrentStageImage();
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
        int stageNumber = currentStageIndex >= 0
            ? GetStageNumberByIndex(currentStageIndex)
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
        if (profile != null && !PlayerContentGate.CanAccess(profile))
        {
            PlayerContentGate.ShowLocked(PlayerContentGate.GetContentId(profile));
            return;
        }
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
        return TryGetAdjacentStageIndex(-1, out _);
    }

    bool CanMoveRight()
    {
        return TryGetAdjacentStageIndex(1, out _);
    }

    bool CanStartCurrentStage()
    {
        return currentStageProfile != null && IsStageUnlocked(currentStageProfile);
    }

    bool IsValidStageIndex(int stageIndex)
    {
        if (stageIndex < 0)
        {
            return false;
        }

        if (IsSingleRootStageMode())
        {
            return stageIndex < GetStageCount();
        }

        return stages != null
            && stageIndex < stages.Length
            && stages[stageIndex] != null;
    }

    bool TryFindStageIndexById(int stageId, out int stageIndex)
    {
        stageIndex = -1;

        int stageCount = GetStageCount();
        for (int i = 0; i < stageCount; i++)
        {
            if (GetStageNumberByIndex(i) == stageId)
            {
                stageIndex = i;
                return true;
            }
        }

        return false;
    }

    bool IsSingleRootStageMode()
    {
        CacheStageRoot();
        if (stageRoot == null)
        {
            return false;
        }

        return stageRoot.StageVisualCount > 0 || CountAssignedStages() <= 1;
    }

    int GetStageCount()
    {
        if (IsSingleRootStageMode())
        {
            return GetSingleRootStageCount();
        }

        return stages != null ? stages.Length : 0;
    }

    int GetSingleRootStageCount()
    {
        int count = GetProfileGroupCount();
        StageScript root = GetStageRoot();
        if (root != null)
        {
            count = Mathf.Max(count, root.StageVisualCount);
        }

        return Mathf.Max(1, count);
    }

    int CountAssignedStages()
    {
        if (stages == null)
        {
            return 0;
        }

        int count = 0;
        foreach (StageScript stage in stages)
        {
            if (stage != null)
            {
                count++;
            }
        }

        return count;
    }

    int GetProfileGroupCount()
    {
        return stageProfileGroups != null ? stageProfileGroups.Length : 0;
    }

    int GetStageNumberByIndex(int stageIndex)
    {
        if (stageProfileGroups != null
            && stageIndex >= 0
            && stageIndex < stageProfileGroups.Length
            && stageProfileGroups[stageIndex] != null)
        {
            return stageProfileGroups[stageIndex].StageNumber;
        }

        if (stages != null
            && stageIndex >= 0
            && stageIndex < stages.Length
            && stages[stageIndex] != null)
        {
            return stages[stageIndex].StageId;
        }

        return Mathf.Max(1, stageIndex + 1);
    }

    StageScript GetStageScriptByIndex(int stageIndex)
    {
        if (IsSingleRootStageMode())
        {
            return GetStageRoot();
        }

        if (stages != null
            && stageIndex >= 0
            && stageIndex < stages.Length
            && stages[stageIndex] != null)
        {
            return stages[stageIndex];
        }

        return GetStageRoot();
    }

    bool TryGetAdjacentStageIndex(int direction, out int stageIndex)
    {
        stageIndex = -1;
        if (direction == 0 || currentStageIndex < 0)
        {
            return false;
        }

        int stageCount = GetStageCount();
        for (int index = currentStageIndex + direction;
             index >= 0 && index < stageCount;
             index += direction)
        {
            if (IsValidStageIndex(index))
            {
                stageIndex = index;
                return true;
            }
        }

        return false;
    }

    StageScript GetStageRoot()
    {
        CacheStageRoot();
        return stageRoot;
    }

    void RefreshCurrentStageImage()
    {
        StageScript stageScript = GetStageScriptByIndex(currentStageIndex);
        if (stageScript != null)
        {
            stageScript.ApplyStageProfileVisual(currentStageProfile);
        }
    }

    void CacheStageRoot()
    {
        if (stageRoot != null)
        {
            return;
        }

        if (stages != null)
        {
            StageScript onlyAssignedStage = null;
            foreach (StageScript stage in stages)
            {
                if (stage != null)
                {
                    if (onlyAssignedStage != null)
                    {
                        onlyAssignedStage = null;
                        break;
                    }

                    onlyAssignedStage = stage;
                }
            }

            if (onlyAssignedStage != null)
            {
                stageRoot = onlyAssignedStage;
                return;
            }
        }

        StageScript[] foundStages = FindObjectsByType<StageScript>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        StageScript visualRoot = null;
        foreach (StageScript stage in foundStages)
        {
            if (stage == null || stage.StageVisualCount <= 0)
            {
                continue;
            }

            if (visualRoot != null)
            {
                return;
            }

            visualRoot = stage;
        }

        stageRoot = visualRoot;
    }
}
