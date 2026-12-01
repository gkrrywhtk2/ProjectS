using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum DailyDungeonType
{
    Gold,
    Gem
}

[System.Serializable]
public class DailyDungeonLevelEntry
{
    [SerializeField] private StageSpawnProfile stageProfile;
    [SerializeField, Min(0)] private int recommendedCombatPower;

    public StageSpawnProfile StageProfile => stageProfile;
    public int RecommendedCombatPower => Mathf.Max(0, recommendedCombatPower);
}

[System.Serializable]
public class DailyDungeonConfig
{
    [SerializeField] private DailyDungeonType dungeonType;
    [SerializeField] private string displayName;
    [SerializeField, Min(0)] private int dungeonKeyCost = 1;
    [SerializeField] private DailyDungeonLevelEntry[] levels = new DailyDungeonLevelEntry[9];

    public DailyDungeonType DungeonType => dungeonType;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName)
        ? GetDefaultDisplayName(dungeonType)
        : displayName;
    public int DungeonKeyCost => Mathf.Max(0, dungeonKeyCost);
    public int LevelCount => levels != null && levels.Length > 0 ? levels.Length : 0;

    public DailyDungeonLevelEntry GetLevelEntry(int level)
    {
        if (levels == null || levels.Length == 0)
        {
            return null;
        }

        int index = Mathf.Clamp(level, 1, levels.Length) - 1;
        return levels[index];
    }

    static string GetDefaultDisplayName(DailyDungeonType dungeonType)
    {
        return dungeonType switch
        {
            DailyDungeonType.Gem => "Gem Dungeon",
            _ => "Gold Dungeon"
        };
    }
}

public class SelectLevel_DailyDungeon : MonoBehaviour
{
    [Header("Shared Level UI")]
    public SelectLEVEL selectLevel;
    public TMP_Text dungeonTitle;
    public TMP_Text recommendedCP;
    public TMP_Text keyCost;

    [Header("Expected Reward")]
    public GameObject resultContentRoot;
    public ItemFrameData itemFrame;

    [Header("Dungeon Data")]
    [SerializeField] private DailyDungeonConfig[] dungeonConfigs;
    [SerializeField] private DailyDungeonType defaultDungeonType = DailyDungeonType.Gold;
    [SerializeField, Range(1, 9)] private int selectedLevel = 1;

    [Header("Start")]
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private GameStartSetupManager gameStartSetupManager;
    [SerializeField] private StageProgressManager stageProgressManager;
    [SerializeField] private GameObject rootToHideOnStart;
    [SerializeField] private bool spendDungeonKeyOnStart = true;
    [SerializeField] private bool saveCurrencyOnStart = true;

    readonly List<ItemFrameData> spawnedRewardFrames = new();
    DailyDungeonConfig currentConfig;
    bool buttonsBound;

    public DailyDungeonType CurrentDungeonType => currentConfig != null
        ? currentConfig.DungeonType
        : defaultDungeonType;
    public int SelectedLevel => selectedLevel;
    public StageSpawnProfile CurrentStageProfile => GetCurrentStageProfile();

    private void Awake()
    {
        CacheReferences();
        BindButtons();
    }

    private void OnEnable()
    {
        CacheReferences();
        BindButtons();

        if (currentConfig == null)
        {
            OpenDungeon(defaultDungeonType);
            return;
        }

        Refresh();
    }

    public void OpenGoldDungeon()
    {
        OpenDungeon(DailyDungeonType.Gold);
    }

    public void OpenGemDungeon()
    {
        OpenDungeon(DailyDungeonType.Gem);
    }

    public void OpenDiamondDungeon()
    {
        OpenGemDungeon();
    }

    public void OpenDungeon(DailyDungeonType dungeonType)
    {
        string contentId = dungeonType == DailyDungeonType.Gold ? PlayerContentAccess.DailyGold : PlayerContentAccess.DailyGem;
        if (!PlayerContentGate.CanAccess(contentId))
        {
            PlayerContentGate.ShowLocked(contentId);
            return;
        }
        DailyDungeonConfig config = FindConfig(dungeonType);
        if (config == null)
        {
            Debug.LogWarning($"[SelectLevel_DailyDungeon] {dungeonType} config is missing.", this);
            return;
        }

        currentConfig = config;
        selectedLevel = Mathf.Clamp(selectedLevel, 1, GetCurrentMaxLevel());
        gameObject.SetActive(true);
        Refresh();
    }

    public void OnClickPreviousLevel()
    {
        ChangeLevel(-1);
    }

    public void OnClickNextLevel()
    {
        ChangeLevel(1);
    }

    public void OnClickStartDungeon()
    {
        StageSpawnProfile profile = GetCurrentStageProfile();
        if (profile == null)
        {
            Debug.LogWarning("[SelectLevel_DailyDungeon] Cannot start because current stage profile is missing.", this);
            return;
        }

        CacheReferences();

        if (!IsDungeonLevelUnlocked(profile))
        {
            ShowDungeonLevelLockedToast(profile);
            RefreshStartVisual(profile);
            return;
        }

        EnsureGameStartSetupManager();
        if (gameStartSetupManager == null)
        {
            Debug.LogWarning("[SelectLevel_DailyDungeon] GameStartSetupManager reference is missing.", this);
            return;
        }

        // Connected sessions consume the key once in the server-issued battle run.
        if (BackendSession.State != BackendSessionState.Ready && spendDungeonKeyOnStart && !TrySpendDungeonKey())
        {
            ToastMessage.Instance?.ShowNotEnoughDungeonKey();
            Debug.Log($"[SelectLevel_DailyDungeon] Not enough dungeon key. Required: {GetCurrentDungeonKeyCost()}, Current: {GetCurrentDungeonKeyCount()}", this);
            return;
        }

        if (BackendSession.State != BackendSessionState.Ready) HideRootOnStart();
        gameStartSetupManager.PrepareAndStartStage(null, profile);
    }

    public void Refresh()
    {
        DailyDungeonLevelEntry entry = GetCurrentLevelEntry();
        StageSpawnProfile profile = entry?.StageProfile;

        RefreshDungeonTitle();
        RefreshLevelPresentation(profile);
        RefreshRecommendedCombatPower(entry);
        RefreshKeyCost();
        RefreshExpectedRewards(profile);
        RefreshArrowButtons();
        RefreshStartVisual(profile);
    }

    void ChangeLevel(int direction)
    {
        int nextLevel = Mathf.Clamp(selectedLevel + direction, 1, GetCurrentMaxLevel());
        if (selectedLevel == nextLevel)
        {
            RefreshArrowButtons();
            return;
        }

        selectedLevel = nextLevel;
        Refresh();
    }

    void RefreshDungeonTitle()
    {
        if (dungeonTitle != null)
        {
            dungeonTitle.text = currentConfig != null ? currentConfig.DisplayName : string.Empty;
        }
    }

    void RefreshLevelPresentation(StageSpawnProfile profile)
    {
        if (selectLevel != null)
        {
            selectLevel.SetProfileWithoutMonsterFrames(profile);
        }
    }

    void RefreshRecommendedCombatPower(DailyDungeonLevelEntry entry)
    {
        if (recommendedCP == null)
        {
            return;
        }

        int combatPower = entry != null ? entry.RecommendedCombatPower : 0;
        recommendedCP.text = combatPower > 0 ? combatPower.ToString() : "-";
    }

    void RefreshKeyCost()
    {
        if (keyCost == null)
        {
            return;
        }

        keyCost.text = currentConfig != null
            ? currentConfig.DungeonKeyCost.ToString()
            : string.Empty;
    }

    void RefreshExpectedRewards(StageSpawnProfile profile)
    {
        ClearExpectedRewardFrames();

        if (resultContentRoot == null || itemFrame == null)
        {
            return;
        }

        IReadOnlyList<RewardItemStack> rewards = GetExpectedRewards(profile);
        for (int index = 0; index < rewards.Count; index++)
        {
            RewardItemStack reward = rewards[index];
            if (!reward.IsValid)
            {
                continue;
            }

            ItemFrameData frame = Instantiate(itemFrame, resultContentRoot.transform);
            RectTransform frameRect = frame.GetComponent<RectTransform>();
            if (frameRect != null)
            {
                frameRect.sizeDelta = new Vector2(190f, 190f);
            }

            frame.gameObject.SetActive(true);
            frame.Bind(reward);
            spawnedRewardFrames.Add(frame);
        }
    }

    static IReadOnlyList<RewardItemStack> GetExpectedRewards(StageSpawnProfile profile)
    {
        StageResultReward resultReward = profile != null ? profile.ResultReward : null;
        if (resultReward == null)
            return System.Array.Empty<RewardItemStack>();

        // The server settles with the published reward table; show that amount when it has been sent.
        IReadOnlyList<RewardItemStack> local = resultReward.PerfectClearRewards;
        if (!ServerBalanceCache.TryGetDungeonReward(profile.StageNumber, profile.StageLevel, true, out string itemId, out int count))
            return local;

        List<RewardItemStack> published = new(local.Count);
        for (int index = 0; index < local.Count; index++)
        {
            RewardItemStack reward = local[index];
            published.Add(reward.IsValid && reward.Item.ItemId == itemId ? new RewardItemStack(reward.Item, count) : reward);
        }

        return published;
    }

    void ClearExpectedRewardFrames()
    {
        for (int index = spawnedRewardFrames.Count - 1; index >= 0; index--)
        {
            ItemFrameData frame = spawnedRewardFrames[index];
            if (frame != null)
            {
                Destroy(frame.gameObject);
            }
        }

        spawnedRewardFrames.Clear();
    }

    void RefreshArrowButtons()
    {
        int maxLevel = GetCurrentMaxLevel();
        SetButtonActive(selectLevel != null ? selectLevel.LeftButton : null, selectedLevel > 1);
        SetButtonActive(selectLevel != null ? selectLevel.RightButton : null, selectedLevel < maxLevel);
    }

    void RefreshStartVisual(StageSpawnProfile profile)
    {
        bool canStart = IsDungeonLevelUnlocked(profile);
        if (selectLevel != null && selectLevel.playbuttonvisual != null)
        {
            selectLevel.playbuttonvisual.Refresh(canStart);
        }

        if (selectLevel != null && selectLevel.energyRoot != null)
        {
            selectLevel.energyRoot.gameObject.SetActive(canStart);
        }
    }

    bool TrySpendDungeonKey()
    {
        int cost = GetCurrentDungeonKeyCost();
        if (cost <= 0)
        {
            return true;
        }

        if (currencyManager == null || !currencyManager.TrySpendDungeonKey(cost))
        {
            return false;
        }

        if (saveCurrencyOnStart)
        {
            PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet);
        }

        return true;
    }

    int GetCurrentDungeonKeyCost()
    {
        return currentConfig != null ? currentConfig.DungeonKeyCost : 0;
    }

    int GetCurrentDungeonKeyCount()
    {
        return currencyManager != null ? currencyManager.DungeonKey : 0;
    }

    bool IsDungeonLevelUnlocked(StageSpawnProfile profile)
    {
        if (profile == null)
        {
            return false;
        }

        EnsureStageProgressManager();
        return stageProgressManager != null && stageProgressManager.IsStageUnlocked(profile);
    }

    void ShowDungeonLevelLockedToast(StageSpawnProfile profile)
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

        ToastMessage.Instance?.ShowDailyDungeonStageLocked(requirement.RequiredStageLevel);
    }

    DailyDungeonLevelEntry GetCurrentLevelEntry()
    {
        return currentConfig?.GetLevelEntry(selectedLevel);
    }

    StageSpawnProfile GetCurrentStageProfile()
    {
        return GetCurrentLevelEntry()?.StageProfile;
    }

    int GetCurrentMaxLevel()
    {
        return currentConfig != null && currentConfig.LevelCount > 0
            ? Mathf.Min(9, currentConfig.LevelCount)
            : 9;
    }

    DailyDungeonConfig FindConfig(DailyDungeonType dungeonType)
    {
        if (dungeonConfigs == null)
        {
            return null;
        }

        for (int index = 0; index < dungeonConfigs.Length; index++)
        {
            DailyDungeonConfig config = dungeonConfigs[index];
            if (config != null && config.DungeonType == dungeonType)
            {
                return config;
            }
        }

        return null;
    }

    void BindButtons()
    {
        if (buttonsBound || selectLevel == null)
        {
            return;
        }

        if (selectLevel.StartButton != null)
        {
            selectLevel.StartButton.onClick.AddListener(OnClickStartDungeon);
        }

        if (selectLevel.LeftButton != null)
        {
            selectLevel.LeftButton.onClick.AddListener(OnClickPreviousLevel);
        }

        if (selectLevel.RightButton != null)
        {
            selectLevel.RightButton.onClick.AddListener(OnClickNextLevel);
        }

        buttonsBound = true;
    }

    void CacheReferences()
    {
        if (selectLevel == null)
        {
            selectLevel = GetComponent<SelectLEVEL>();
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (gameStartSetupManager == null)
        {
            gameStartSetupManager = FindFirstObjectByType<GameStartSetupManager>();
        }

        if (stageProgressManager == null)
        {
            stageProgressManager = FindFirstObjectByType<StageProgressManager>();
        }

        if (rootToHideOnStart == null)
        {
            rootToHideOnStart = gameObject;
        }
    }

    void EnsureGameStartSetupManager()
    {
        if (gameStartSetupManager != null)
        {
            return;
        }

        gameStartSetupManager = FindFirstObjectByType<GameStartSetupManager>();
        if (gameStartSetupManager != null)
        {
            return;
        }

        StageManager stageManager = FindFirstObjectByType<StageManager>();
        if (stageManager != null)
        {
            gameStartSetupManager = stageManager.GetComponent<GameStartSetupManager>();
            if (gameStartSetupManager == null)
            {
                gameStartSetupManager = stageManager.gameObject.AddComponent<GameStartSetupManager>();
            }

            return;
        }

        gameStartSetupManager = gameObject.AddComponent<GameStartSetupManager>();
    }

    void EnsureStageProgressManager()
    {
        if (stageProgressManager != null)
        {
            return;
        }

        stageProgressManager = FindFirstObjectByType<StageProgressManager>();
        if (stageProgressManager != null)
        {
            return;
        }

        StageManager stageManager = FindFirstObjectByType<StageManager>();
        if (stageManager != null)
        {
            stageProgressManager = stageManager.GetComponent<StageProgressManager>();
            if (stageProgressManager == null)
            {
                stageProgressManager = stageManager.gameObject.AddComponent<StageProgressManager>();
            }

            return;
        }

        stageProgressManager = gameObject.AddComponent<StageProgressManager>();
    }

    void HideRootOnStart()
    {
        if (rootToHideOnStart != null)
        {
            rootToHideOnStart.SetActive(false);
        }
    }

    static void SetButtonActive(Button target, bool isActive)
    {
        if (target == null)
        {
            return;
        }

        target.interactable = isActive;
        target.gameObject.SetActive(isActive);
    }
}
