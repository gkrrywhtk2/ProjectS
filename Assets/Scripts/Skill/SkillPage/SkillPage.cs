using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillPage : MonoBehaviour
{
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private GlobalStat globalStat;
    [SerializeField, Min(0)] private int fallbackUpgradeGoldCost = 100;
    [SerializeField, Min(1)] private int fallbackMaxLevel = 10;
    [SerializeField] private SkillFrame skillFramePrefab;
    [SerializeField] private Transform content;
    [SerializeField] private GameObject skillInfoUI;
    [SerializeField] private SkillInfo skillInfo;
    public GlobalStatPopup globalStatPopup;
    public TMP_Text globalATK_value;

    readonly List<SkillDefinitionSO> skillDefinitions = new();
    readonly List<SkillFrame> skillFrames = new();
    public LevelUpCheckUI LevelUpCheckUI;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        Refresh();
    }

    void OnDisable()
    {
        CloseSkillInfoUI();
    }

    public void Refresh()
    {
        CacheReferences();

        if (skillManager == null || skillFramePrefab == null || content == null)
        {
            Debug.LogWarning("[SkillPage] Missing reference for skill page refresh.", this);
            return;
        }

        EnsureSkillProgressManager();
        BuildSkillDefinitionList();

        UserSkillCollectionData userSkillCollectionData =
            skillProgressManager.EnsureLoaded(skillDefinitions);

        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);

        Dictionary<int, SkillProgressData> progressBySkillId = BuildProgressLookup(userSkillCollectionData);

        EnsureFrameCount(skillDefinitions.Count);

        for (int index = 0; index < skillFrames.Count; index++)
        {
            SkillFrame frame = skillFrames[index];
            if (frame == null)
            {
                continue;
            }

            if (index >= skillDefinitions.Count)
            {
                frame.gameObject.SetActive(false);
                continue;
            }

            SkillDefinitionSO skillDefinition = skillDefinitions[index];
            progressBySkillId.TryGetValue(skillDefinition.SkillId, out SkillProgressData progressData);

            int currentLevel = progressData != null ? Mathf.Max(0, progressData.level) : 0;
            int requiredExp = skillDefinition.GetUpgradeExpCostForLevel(currentLevel);
            int upgradeGoldCost = skillDefinition.GetUpgradeGoldCostForLevel(currentLevel, fallbackUpgradeGoldCost);
            int maxLevel = Mathf.Max(fallbackMaxLevel, skillDefinition.MaxPermanentLevel);

            frame.Refresh(new SkillFrameViewData(
                skillDefinition,
                progressData,
                FindStatDisplayProvider(skillDefinition.SkillId),
                requiredExp,
                upgradeGoldCost,
                maxLevel));
        }

        RefreshGlobalAttackValue();
        globalStatPopup?.Refresh();
    }

    void EnsureFrameCount(int requiredCount)
    {
        while (skillFrames.Count < requiredCount)
        {
            SkillFrame frame = Instantiate(skillFramePrefab, content);
            frame.Initialize(OpenSkillInfoUI);
            skillFrames.Add(frame);
        }
    }

    void OpenSkillInfoUI(SkillFrameViewData viewData)
    {
        if (viewData.SkillDefinition == null || viewData.ProgressData?.isOwned != true)
        {
            return;
        }

        CacheReferences();

        if (skillInfoUI == null)
        {
            Debug.LogWarning("[SkillPage] SkillInfoUI reference is missing.", this);
            return;
        }

        skillInfoUI.SetActive(true);
        if (viewData.ProgressData?.isOwned == true)
            SkillUnlockNotifications.MarkSeen(viewData.SkillDefinition.SkillId);
        CacheSkillInfo();
        if (skillInfo != null)
        {
            skillInfo.SetUpgradeRequestedHandler(OpenLevelUpCheckUI);
            skillInfo.Refresh(viewData);
        }
    }

    void CloseSkillInfoUI()
    {
        LevelUpCheckUI?.Hide();

        if (skillInfoUI != null)
        {
            skillInfoUI.SetActive(false);
        }
    }

    public void OpenGlobalStatPopup()
    {
        CacheReferences();

        if (globalStatPopup == null)
        {
            Debug.LogWarning("[SkillPage] GlobalStatPopup reference is missing.", this);
            return;
        }

        globalStatPopup.gameObject.SetActive(true);
        globalStatPopup.Refresh();
    }

    void OpenLevelUpCheckUI(SkillFrameViewData viewData)
    {
        CacheReferences();

        if (!HasValidUpgradeData(viewData, true))
        {
            return;
        }

        if (LevelUpCheckUI == null)
        {
            Debug.LogWarning("[SkillPage] LevelUpCheckUI reference is missing.", this);
            return;
        }

        SkillProgressData progressData = viewData.ProgressData;
        int currentExp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        int requiredExp = Mathf.Max(1, viewData.RequiredExp);
        int currentGold = currencyManager != null ? currencyManager.Gold : 0;
        int requiredGold = Mathf.Max(0, viewData.UpgradeGoldCost);

        LevelUpCheckUI.Refresh(
            viewData.SkillDefinition.Icon,
            viewData.SkillDefinition.IconColor,
            currentExp,
            requiredExp,
            currentGold,
            requiredGold,
            () => ConfirmSkillUpgrade(viewData));
    }

    void ConfirmSkillUpgrade(SkillFrameViewData viewData)
    {
        CacheReferences();

        if (IsUpgradeResourceInsufficient(viewData))
        {
            if (currencyManager != null && currencyManager.Gold < Mathf.Max(0, viewData.UpgradeGoldCost))
                currencyManager.NotifyInsufficientCurrency(CurrencyKind.Gold);
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            return;
        }

        if (!CanUpgradeSkill(viewData, true))
        {
            return;
        }

        int requiredGold = Mathf.Max(0, viewData.UpgradeGoldCost);
        if (currencyManager != null && !currencyManager.TrySpendGold(requiredGold))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            Debug.LogWarning(
                $"[SkillPage] Not enough gold to upgrade skillId {viewData.SkillDefinition.SkillId}. Required: {requiredGold}, Current: {currencyManager.Gold}",
                this);
            return;
        }

        bool didUpgrade = skillProgressManager.TryUpgrade(
            skillDefinitions,
            viewData.SkillDefinition.SkillId,
            viewData.RequiredExp,
            viewData.MaxLevel);
        if (!didUpgrade)
        {
            Debug.LogWarning($"[SkillPage] Failed to upgrade skillId {viewData.SkillDefinition.SkillId}.", this);
            return;
        }

        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Skills | PlayerDataDomain.Wallet);
        UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, UiAudioFeedback.Begin());
        LevelUpCheckUI?.Hide();
        Refresh();

        SkillProgressData upgradedProgressData = skillProgressManager.GetProgress(
            skillDefinitions,
            viewData.SkillDefinition.SkillId);
        int currentLevel = upgradedProgressData != null ? Mathf.Max(0, upgradedProgressData.level) : 0;
        SkillFrameViewData refreshedViewData = new(
            viewData.SkillDefinition,
            upgradedProgressData,
            FindStatDisplayProvider(viewData.SkillDefinition.SkillId),
            viewData.SkillDefinition.GetUpgradeExpCostForLevel(currentLevel),
            viewData.SkillDefinition.GetUpgradeGoldCostForLevel(currentLevel, fallbackUpgradeGoldCost),
            viewData.MaxLevel);
        skillInfo?.Refresh(refreshedViewData);
    }

    bool CanUpgradeSkill(SkillFrameViewData viewData, bool logFailure)
    {
        if (!HasValidUpgradeData(viewData, logFailure))
        {
            return false;
        }

        SkillProgressData progressData = viewData.ProgressData;
        int skillId = viewData.SkillDefinition.SkillId;
        int currentLevel = Mathf.Max(0, progressData.level);
        int maxLevel = Mathf.Max(1, viewData.MaxLevel);
        if (!progressData.isOwned)
        {
            if (logFailure)
            {
                Debug.LogWarning($"[SkillPage] SkillId {skillId} is not owned.", this);
            }

            return false;
        }

        if (currentLevel >= maxLevel)
        {
            if (logFailure)
            {
                Debug.LogWarning($"[SkillPage] SkillId {skillId} is already max level. Level: {currentLevel}, Max: {maxLevel}", this);
            }

            return false;
        }

        int currentExp = Mathf.Max(0, progressData.exp);
        int requiredExp = Mathf.Max(1, viewData.RequiredExp);
        if (currentExp < requiredExp)
        {
            if (logFailure)
            {
                Debug.LogWarning($"[SkillPage] Not enough skill EXP to upgrade skillId {skillId}. Required: {requiredExp}, Current: {currentExp}", this);
            }

            return false;
        }

        int currentGold = currencyManager != null ? currencyManager.Gold : 0;
        int requiredGold = Mathf.Max(0, viewData.UpgradeGoldCost);
        if (currentGold < requiredGold)
        {
            if (logFailure)
            {
                Debug.LogWarning($"[SkillPage] Not enough gold to upgrade skillId {skillId}. Required: {requiredGold}, Current: {currentGold}", this);
            }

            return false;
        }

        return true;
    }

    bool IsUpgradeResourceInsufficient(SkillFrameViewData viewData)
    {
        if (!HasValidUpgradeData(viewData, false))
        {
            return false;
        }

        SkillProgressData progressData = viewData.ProgressData;
        int currentExp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        int requiredExp = Mathf.Max(1, viewData.RequiredExp);
        if (currentExp < requiredExp)
        {
            return true;
        }

        int currentGold = currencyManager != null ? currencyManager.Gold : 0;
        int requiredGold = Mathf.Max(0, viewData.UpgradeGoldCost);
        return currentGold < requiredGold;
    }

    bool HasValidUpgradeData(SkillFrameViewData viewData, bool logFailure)
    {
        if (viewData.SkillDefinition != null && viewData.ProgressData != null)
        {
            return true;
        }

        if (logFailure)
        {
            Debug.LogWarning("[SkillPage] Cannot upgrade because skill data is missing.", this);
        }

        return false;
    }

    void BuildSkillDefinitionList()
    {
        skillDefinitions.Clear();

        IReadOnlyList<SkillDefinitionSO> definitions = skillManager.GetSkillDefinitions();
        foreach (SkillDefinitionSO skillDefinition in definitions)
        {
            if (skillDefinition != null)
            {
                skillDefinitions.Add(skillDefinition);
            }
        }

        skillDefinitions.Sort((left, right) =>
        {
            int orderCompare = left.Order.CompareTo(right.Order);
            return orderCompare != 0
                ? orderCompare
                : left.SkillId.CompareTo(right.SkillId);
        });
    }

    static Dictionary<int, SkillProgressData> BuildProgressLookup(UserSkillCollectionData userSkillCollectionData)
    {
        Dictionary<int, SkillProgressData> progressBySkillId = new();

        if (userSkillCollectionData?.skills == null)
        {
            return progressBySkillId;
        }

        foreach (SkillProgressData progressData in userSkillCollectionData.skills)
        {
            if (progressData != null)
            {
                progressBySkillId[progressData.skillId] = progressData;
            }
        }

        return progressBySkillId;
    }

    ISkillStatDisplayProvider FindStatDisplayProvider(int skillId)
    {
        if (skillManager == null)
        {
            return null;
        }

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot == null || slot.SkillId != skillId)
            {
                continue;
            }

            return slot.RuntimeManagerComponent as ISkillStatDisplayProvider;
        }

        return null;
    }

    void EnsureSkillProgressManager()
    {
        if (skillProgressManager != null)
        {
            return;
        }

        skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        if (skillProgressManager != null)
        {
            return;
        }

        GameObject managerObject = new(nameof(SkillProgressManager));
        skillProgressManager = managerObject.AddComponent<SkillProgressManager>();
    }

    void RefreshGlobalAttackValue()
    {
        if (globalATK_value == null)
        {
            return;
        }

        CacheGlobalStat();
        float attackPower = globalStat != null ? globalStat.AttackPower : 0f;
        globalATK_value.text = "+" + FormatStatNumber(attackPower);
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        CacheGlobalStat();

        if (content == null)
        {
            content = transform;
        }

        if (skillInfoUI == null)
        {
            SkillInfo foundSkillInfo = FindFirstObjectByType<SkillInfo>(FindObjectsInactive.Include);
            if (foundSkillInfo != null)
            {
                skillInfo = foundSkillInfo;
                skillInfoUI = FindSkillInfoRoot(foundSkillInfo.transform);
            }
        }

        if (globalStatPopup == null)
        {
            globalStatPopup = FindFirstObjectByType<GlobalStatPopup>(FindObjectsInactive.Include);
        }

        CacheSkillInfo();
    }

    void CacheGlobalStat()
    {
        if (globalStat == null)
        {
            globalStat = FindFirstObjectByType<GlobalStat>();
        }
    }

    void CacheSkillInfo()
    {
        if (skillInfo == null && skillInfoUI != null)
        {
            skillInfo = skillInfoUI.GetComponentInChildren<SkillInfo>(true);
        }
    }

    static GameObject FindSkillInfoRoot(Transform startTransform)
    {
        Transform current = startTransform;
        while (current != null)
        {
            if (current.name == "SkillInfoUI")
            {
                return current.gameObject;
            }

            current = current.parent;
        }

        return startTransform != null ? startTransform.gameObject : null;
    }

    static string FormatStatNumber(float value)
    {
        return Mathf.Approximately(value, Mathf.Round(value))
            ? Mathf.RoundToInt(value).ToString()
            : value.ToString("F1", ProjectSLocalization.CultureFor());
    }
}
