using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Serialization;
using UnityEngine.UI;

public enum StageDifficultyLevel
{
    Normal,
    Hard,
    VeryHard
}

[System.Serializable]
public class StageDifficultyColorPreset
{
    public Color bg = new Color(0.066f, 0.298f, 0.753f, 1f);
    public Color middle = new Color(0.078f, 0.506f, 0.949f, 1f);
    public Color top = new Color(0.192f, 0.702f, 1f, 1f);
    public Color topLight = new Color(0.541f, 0.894f, 1f, 1f);
    public Color topLine = new Color(0.047f, 0.204f, 0.588f, 1f);
    public Color label = new Color(0.031f, 0.204f, 0.659f, 1f);
    public Color labelInner = new Color(0.243f, 0.784f, 1f, 1f);
}

public class SelectLEVEL : MonoBehaviour
{
    [SerializeField] private StageSpawnProfile profile;
    [SerializeField] private bool bindButtonsAutomatically = true;
    [FormerlySerializedAs("selectButton")]
    [SerializeField] private Button startButton;
    [SerializeField] private Button leftButton;
    [SerializeField] private Button rightButton;

    public TMP_Text levelName;//LEVEL x
    public GameObject mobiconparent;
    public MonsterFrame monsterframe;
    public Image bg;
    public Image middle;
    public Image top;
    public Image top_light;
    public Image top_line;
    public Image label_;
    public Image label_inner;
    public TMP_Text defficultyLevel;
    public PlayButtonVisual playbuttonvisual;
    public Image energyRoot;
    public StageRewardBoxTable RewardBoxTable => rewardBoxTable;
    public bool ShowsRewardBoxes => showRewardBoxes;
    public Button StartButton => startButton;
    public Button LeftButton => leftButton;
    public Button RightButton => rightButton;

    [Header("Difficulty Color Presets")]
    [SerializeField] private StageDifficultyColorPreset normalColorPreset = new StageDifficultyColorPreset();
    [SerializeField] private StageDifficultyColorPreset hardColorPreset = new StageDifficultyColorPreset()
    {
        bg = new Color(0.294f, 0.075f, 0.659f, 1f),
        middle = new Color(0.514f, 0.169f, 0.855f, 1f),
        top = new Color(0.714f, 0.341f, 1f, 1f),
        topLight = new Color(0.898f, 0.651f, 1f, 1f),
        topLine = new Color(0.176f, 0.027f, 0.431f, 1f),
        label = new Color(0.329f, 0.067f, 0.616f, 1f),
        labelInner = new Color(0.816f, 0.478f, 1f, 1f)
    };
    [SerializeField] private StageDifficultyColorPreset veryHardColorPreset = new StageDifficultyColorPreset()
    {
        bg = new Color(0.655f, 0.055f, 0.137f, 1f),
        middle = new Color(0.914f, 0.137f, 0.208f, 1f),
        top = new Color(1f, 0.298f, 0.341f, 1f),
        topLight = new Color(1f, 0.604f, 0.604f, 1f),
        topLine = new Color(0.431f, 0.016f, 0.082f, 1f),
        label = new Color(0.663f, 0.047f, 0.118f, 1f),
        labelInner = new Color(1f, 0.361f, 0.404f, 1f)
    };

    readonly List<MonsterFrame> spawnedMonsterFrames = new();
    StageManager stageManager;
    StageProgressManager stageProgressManager;
    bool selectButtonBound;
    public BoxFrame[] boxFrames;
    [SerializeField] private StageRewardBoxTable rewardBoxTable;
    [SerializeField] private bool showRewardBoxes = true;

    private void Awake()
    {
        if (bindButtonsAutomatically)
        {
            BindSelectButton();
        }
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        if (bindButtonsAutomatically)
        {
            BindSelectButton();
        }

        Refresh();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        if (showRewardBoxes && RemoteEconomyCoordinator.Existing != null)
            RemoteEconomyCoordinator.Existing.EndStageRewardBatch();
    }

    private void HandleLocaleChanged(Locale locale)
    {
        RefreshLevelName(profile);
        RefreshDifficultyLabel(profile);
    }

    public void Initialize(StageManager manager, StageSpawnProfile stageProfile)
    {
        stageManager = manager;
        Refresh(stageProfile);
    }

    public void Refresh()
    {
        Refresh(profile);
    }

    public void Refresh(StageSpawnProfile stageProfile)
    {
        profile = stageProfile;
        RefreshLevelName(stageProfile);
        RefreshDifficulty(stageProfile);
        RefreshMonsterFrames(stageProfile);
        RefreshArrowButtons(stageProfile);
        RefreshRewardBoxes(stageProfile);
        RefreshPlayButtonVisual(stageProfile);
    }

    public void SetProfile(StageSpawnProfile stageProfile)
    {
        Refresh(stageProfile);
    }

    public void SetProfileWithoutMonsterFrames(StageSpawnProfile stageProfile)
    {
        profile = stageProfile;
        RefreshLevelName(stageProfile);
        RefreshDifficulty(stageProfile);
        HideMonsterFrames();
        RefreshRewardBoxes(stageProfile);
        RefreshPlayButtonVisual(stageProfile);
    }

    public void OnClickSelectLevel()
    {
        OnClickStartLevel();
    }

    public void OnClickStartLevel()
    {
        if (profile == null)
        {
            Debug.LogWarning("[SelectLEVEL] Stage profile is missing.", this);
            return;
        }

        if (stageManager == null)
        {
            stageManager = FindFirstObjectByType<StageManager>();
        }

        if (stageManager == null)
        {
            Debug.LogWarning("[SelectLEVEL] StageManager reference is missing.", this);
            return;
        }

        if (!CanStartStage(profile))
        {
            Debug.Log($"[SelectLEVEL] Stage {profile.StageNumber}-{profile.StageLevel} is locked.", this);
            stageManager.ShowStageLockedToast(profile);
            RefreshPlayButtonVisual(profile);
            return;
        }

        stageManager.SelectLevel(profile);
        stageManager.StartSelectedLevel();
    }

    public void OnClickPreviousLevel()
    {
        if (stageManager == null)
        {
            stageManager = FindFirstObjectByType<StageManager>();
        }

        stageManager?.ShowPreviousLevel();
    }

    public void OnClickNextLevel()
    {
        if (stageManager == null)
        {
            stageManager = FindFirstObjectByType<StageManager>();
        }

        stageManager?.ShowNextLevel();
    }

    void RefreshLevelName(StageSpawnProfile stageProfile)
    {
        if (levelName == null)
        {
            return;
        }

        int stageLevel = stageProfile != null ? stageProfile.StageLevel : 1;
        levelName.text = GetLocalizedStageText("stage.level.title", $"LEVEL {stageLevel}", stageLevel);
    }

    void RefreshArrowButtons(StageSpawnProfile stageProfile)
    {
        int stageLevel = stageProfile != null ? stageProfile.StageLevel : 1;
        SetButtonActive(leftButton, stageLevel > 1);
        SetButtonActive(rightButton, stageLevel < 9);
    }

    void RefreshDifficulty(StageSpawnProfile stageProfile)
    {
        StageDifficultyLevel difficulty = GetDifficultyLevel(stageProfile);
        RefreshDifficultyLabel(stageProfile);

        ApplyDifficultyColorPreset(GetDifficultyColorPreset(difficulty));
    }

    void RefreshDifficultyLabel(StageSpawnProfile stageProfile)
    {
        if (defficultyLevel != null)
        {
            defficultyLevel.text = GetDifficultyLabel(GetDifficultyLevel(stageProfile));
        }
    }

    void RefreshMonsterFrames(StageSpawnProfile stageProfile)
    {
        if (mobiconparent != null)
        {
            mobiconparent.SetActive(true);
        }

        List<MonsterFrame> candidateFrames = DeactivateMonsterFrameCandidates();
        if (stageProfile == null || monsterframe == null || mobiconparent == null)
        {
            RefreshMonsterFrameParentPivot(0);
            return;
        }

        List<MonsterData> monsterDatas = BuildMonsterDisplayList(stageProfile);
        for (int index = 0; index < monsterDatas.Count; index++)
        {
            MonsterFrame frame = index < candidateFrames.Count
                ? candidateFrames[index]
                : Instantiate(monsterframe, mobiconparent.transform);
            frame.gameObject.SetActive(true);
            frame.Refresh(monsterDatas[index]);
            spawnedMonsterFrames.Add(frame);
        }

        RefreshMonsterFrameParentPivot(monsterDatas.Count);
    }

    List<MonsterData> BuildMonsterDisplayList(StageSpawnProfile stageProfile)
    {
        List<MonsterData> monsterDatas = new();
        if (stageProfile.WaveSpawns != null)
        {
            for (int waveIndex = 0; waveIndex < stageProfile.WaveSpawns.Count; waveIndex++)
            {
                StageWaveSpawnEntry waveSpawn = stageProfile.WaveSpawns[waveIndex];
                if (waveSpawn?.MonsterGroups == null)
                {
                    continue;
                }

                for (int groupIndex = 0; groupIndex < waveSpawn.MonsterGroups.Count; groupIndex++)
                {
                    AddMonsterData(monsterDatas, waveSpawn.MonsterGroups[groupIndex]?.MonsterData);
                }
            }
        }

        return monsterDatas;
    }

    static void AddMonsterData(List<MonsterData> monsterDatas, MonsterData monsterData)
    {
        if (monsterData == null || monsterDatas.Contains(monsterData))
        {
            return;
        }

        monsterDatas.Add(monsterData);
    }

    List<MonsterFrame> DeactivateMonsterFrameCandidates()
    {
        spawnedMonsterFrames.Clear();
        List<MonsterFrame> candidates = new();
        if (mobiconparent == null)
        {
            return candidates;
        }

        MonsterFrame[] childFrames = mobiconparent.GetComponentsInChildren<MonsterFrame>(true);
        for (int index = 0; index < childFrames.Length; index++)
        {
            MonsterFrame frame = childFrames[index];
            if (frame == null)
            {
                continue;
            }

            frame.SetEmpty();
            frame.gameObject.SetActive(false);
            candidates.Add(frame);
        }

        return candidates;
    }

    void HideMonsterFrames()
    {
        DeactivateMonsterFrameCandidates();
        RefreshMonsterFrameParentPivot(0);
    }

    void RefreshMonsterFrameParentPivot(int activeMonsterFrameCount)
    {
        if (mobiconparent == null)
        {
            return;
        }

        RectTransform parentRectTransform = mobiconparent.GetComponent<RectTransform>();
        if (parentRectTransform == null)
        {
            return;
        }

        Vector2 pivot = parentRectTransform.pivot;
        pivot.x = activeMonsterFrameCount <= 3 ? 0.5f : 0f;
        parentRectTransform.pivot = pivot;
    }

    static StageDifficultyLevel GetDifficultyLevel(StageSpawnProfile stageProfile)
    {
        int stageLevel = stageProfile != null ? stageProfile.StageLevel : 1;
        if (stageLevel <= 3)
        {
            return StageDifficultyLevel.Normal;
        }

        if (stageLevel <= 6)
        {
            return StageDifficultyLevel.Hard;
        }

        return StageDifficultyLevel.VeryHard;
    }

    static string GetDifficultyLabel(StageDifficultyLevel difficulty)
    {
        return difficulty switch
        {
            StageDifficultyLevel.Hard => GetLocalizedStageText("stage.difficulty.hard", "HARD"),
            StageDifficultyLevel.VeryHard => GetLocalizedStageText("stage.difficulty.very_hard", "VERY HARD"),
            _ => GetLocalizedStageText("stage.difficulty.normal", "NORMAL")
        };
    }

    static string GetLocalizedStageText(string key, string fallback, params object[] arguments)
    {
        try
        {
            if (LocalizationSettings.SelectedLocale == null) return fallback;
            var entry = LocalizationSettings.StringDatabase.GetTableEntry("Stage", key);
            if (entry.Entry == null || string.IsNullOrWhiteSpace(entry.Entry.LocalizedValue)) return fallback;
            return entry.Entry.GetLocalizedString(arguments);
        }
        catch (System.Exception)
        {
            // Keep the selection dialog usable while localization is initializing.
            return fallback;
        }
    }

    StageDifficultyColorPreset GetDifficultyColorPreset(StageDifficultyLevel difficulty)
    {
        return difficulty switch
        {
            StageDifficultyLevel.Hard => hardColorPreset,
            StageDifficultyLevel.VeryHard => veryHardColorPreset,
            _ => normalColorPreset
        };
    }

    void ApplyDifficultyColorPreset(StageDifficultyColorPreset preset)
    {
        if (preset == null)
        {
            return;
        }

        SetImageColor(bg, preset.bg);
        SetImageColor(middle, preset.middle);
        SetImageColor(top, preset.top);
        SetImageColor(top_light, preset.topLight);
        SetImageColor(top_line, preset.topLine);
        SetImageColor(label_, preset.label);
        SetImageColor(label_inner, preset.labelInner);
    }

    static void SetImageColor(Image target, Color color)
    {
        if (target != null)
        {
            target.color = color;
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

    void RefreshRewardBoxes(StageSpawnProfile stageProfile)
    {
        if (!showRewardBoxes)
        {
            SetRewardBoxesActive(false);
            return;
        }

        SetRewardBoxesActive(true);
        if (stageProfile == null)
        {
            RefreshRewardBoxLogs(null, null);
            return;
        }

        EnsureStageProgressManager();
        StageLevelProgressData stageProgress = stageProgressManager != null
            ? stageProgressManager.GetOrCreateProgress(stageProfile.StageNumber, stageProfile.StageLevel)
            : null;

        RefreshRewardBoxLogs(stageProfile, stageProgress);
    }

    void RefreshPlayButtonVisual(StageSpawnProfile stageProfile)
    {
        bool canStart = CanStartStage(stageProfile);
        if (playbuttonvisual != null)
        {
            playbuttonvisual.Refresh(canStart);
        }

        SetEnergyRootActive(canStart);
    }

    void SetEnergyRootActive(bool isActive)
    {
        if (energyRoot != null && energyRoot.gameObject.activeSelf != isActive)
        {
            energyRoot.gameObject.SetActive(isActive);
        }
    }

    bool CanStartStage(StageSpawnProfile stageProfile)
    {
        if (stageProfile == null)
        {
            return false;
        }

        if (stageManager == null)
        {
            stageManager = FindFirstObjectByType<StageManager>();
        }

        if (stageManager != null)
        {
            return stageManager.IsStageUnlocked(stageProfile);
        }

        EnsureStageProgressManager();
        return stageProgressManager != null && stageProgressManager.IsStageUnlocked(stageProfile);
    }

    void RefreshRewardBoxLogs(StageSpawnProfile stageProfile, StageLevelProgressData stageProgress)
    {
        for (int boxIndex = 1; boxIndex <= StageProgressManager.RewardBoxCount; boxIndex++)
        {
            StageRewardBoxProgressData boxProgress = StageProgressManager.FindRewardBox(stageProgress, boxIndex);
            RewardItemStack[] rewards = GetRewardBoxRewards(stageProfile, boxIndex);
            BoxFrame boxFrame = GetBoxFrame(boxIndex);
            if (boxFrame != null)
            {
                int stageNumber = stageProfile != null ? stageProfile.StageNumber : 1;
                int stageLevel = stageProfile != null ? stageProfile.StageLevel : 1;
                boxFrame.Refresh(stageNumber, stageLevel, boxIndex, boxProgress, rewards, stageProgressManager);
            }
            else
            {
                bool unlocked = boxProgress != null && boxProgress.unlocked;
                bool claimed = boxProgress != null && boxProgress.claimed;
                Debug.Log($"[SelectLEVEL] Box {boxIndex}: {(unlocked ? "Unlocked" : "Locked")}, Claimed: {claimed}, RewardCount: {rewards.Length}", this);
            }
        }
    }

    RewardItemStack[] GetRewardBoxRewards(StageSpawnProfile stageProfile, int boxIndex)
    {
        if (rewardBoxTable == null || stageProfile == null)
        {
            return System.Array.Empty<RewardItemStack>();
        }

        RewardItemStack[] local = rewardBoxTable.GetRewards(stageProfile.StageNumber, stageProfile.StageLevel, boxIndex);
        // The server pays the published box table (admin "스테이지 클리어 상자 보상"); show that when it has been sent.
        if (!ServerBalanceCache.TryGetStageBoxRewards(
                stageProfile.StageNumber, stageProfile.StageLevel, boxIndex, out RemoteStageBoxItem[] published))
        {
            return local;
        }

        MailRewardCatalog catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        List<RewardItemStack> shown = new(published.Length);
        foreach (RemoteStageBoxItem entry in published)
        {
            if (entry == null || entry.count <= 0)
            {
                continue;
            }

            RewardItemData item = null;
            foreach (RewardItemStack candidate in local)
            {
                if (candidate.Item != null && candidate.Item.ItemId == entry.itemId)
                {
                    item = candidate.Item;
                    break;
                }
            }

            item ??= catalog != null ? catalog.Find(entry.itemId) : null;
            if (item != null)
            {
                shown.Add(new RewardItemStack(item, entry.count));
            }
            else
            {
                Debug.LogWarning($"[SelectLEVEL] No display asset for box reward {entry.itemId}.", this);
            }
        }

        return shown.ToArray();
    }

    BoxFrame GetBoxFrame(int boxIndex)
    {
        int arrayIndex = boxIndex - 1;
        if (boxFrames == null || arrayIndex < 0 || arrayIndex >= boxFrames.Length)
        {
            return null;
        }

        return boxFrames[arrayIndex];
    }

    void SetRewardBoxesActive(bool isActive)
    {
        if (boxFrames == null)
        {
            return;
        }

        for (int index = 0; index < boxFrames.Length; index++)
        {
            if (boxFrames[index] != null)
            {
                boxFrames[index].gameObject.SetActive(isActive);
            }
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

    void BindSelectButton()
    {
        if (selectButtonBound)
        {
            return;
        }

        if (startButton == null)
        {
            startButton = FindChildButton("start");
        }

        if (leftButton == null)
        {
            leftButton = FindChildButton("left");
        }

        if (rightButton == null)
        {
            rightButton = FindChildButton("right");
        }

        if (startButton != null)
        {
            startButton.onClick.AddListener(OnClickStartLevel);
        }

        if (leftButton != null)
        {
            leftButton.onClick.AddListener(OnClickPreviousLevel);
        }

        if (rightButton != null)
        {
            rightButton.onClick.AddListener(OnClickNextLevel);
        }

        selectButtonBound = true;
    }

    Button FindChildButton(string namePart)
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        for (int index = 0; index < buttons.Length; index++)
        {
            Button button = buttons[index];
            if (button != null && button.name.ToLowerInvariant().Contains(namePart))
            {
                return button;
            }
        }

        return null;
    }
}
