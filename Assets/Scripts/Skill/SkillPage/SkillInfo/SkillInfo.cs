using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class SkillInfo : MonoBehaviour
{
    public TMP_Text skill_Name;
    public TMP_Text skill_LV;
    public Image skillIcon;
    public Image skillBorder;
    public TMP_Text skill_Desc;
    public SkillStat[] skillStats;
    public SkillInfo_Milestone[] skillInfo_Milestones;
    public Image skillIcon_small;
    public Image skillBorder_small;
    public TMP_Text gold_Value;
    public TMP_Text exp_Value;
    public Button upgradeButton;
    [SerializeField] private CurrencyManager currencyManager;

    SkillFrameViewData currentViewData;
    bool hasCurrentViewData;
    Action<SkillFrameViewData> upgradeRequested;

    void Awake()
    {
        CacheCurrencyManager();
    }

    void OnEnable()
    {
        CacheCurrencyManager();
        SubscribeCurrencyEvents();
        RefreshGoldValue();
        RefreshExpValue();
    }

    void OnDisable()
    {
        UnsubscribeCurrencyEvents();
        UnbindUpgradeButton();
    }

    public void Refresh(SkillFrameViewData viewData)
    {
        currentViewData = viewData;
        hasCurrentViewData = true;

        SkillDefinitionSO skillDefinition = viewData.SkillDefinition;
        SkillProgressData progressData = viewData.ProgressData;
        if (skillDefinition == null || progressData == null)
        {
            return;
        }

        int currentLevel = Mathf.Max(0, progressData.level);

        if (skill_Name != null)
        {
            skill_Name.text = GetLocalizedString(skillDefinition.DisplayName);
        }

        if (skill_LV != null)
        {
            skill_LV.text = progressData.isOwned ? $"LV.{currentLevel}"
                : SkillUnlockText.Locked(skillDefinition.RequiredPlayerLevel);
        }

        if (skillIcon != null)
        {
            skillIcon.sprite = skillDefinition.Icon;
        }

        if (skillIcon_small != null)
        {
            skillIcon_small.sprite = skillDefinition.Icon;
        }

        if (skillBorder != null)
        {
            skillBorder.color = skillDefinition.IconColor;
        }

        if (skillBorder_small != null)
        {
            skillBorder_small.color = skillDefinition.IconColor;
        }

        if (skill_Desc != null)
        {
            skill_Desc.text = GetLocalizedString(skillDefinition.DetailDescription);
            if (!progressData.isOwned && (skillDefinition.SkillId == 7 || skillDefinition.SkillId == 8))
                skill_Desc.text += "\n" + SkillUnlockText.Signature;
        }

        if (gold_Value != null)
        {
            RefreshGoldValue();
        }

        if (exp_Value != null)
        {
            RefreshExpValue();
        }

        RefreshStats(skillDefinition, viewData.StatDisplayProvider);
        RefreshMilestones(skillDefinition, progressData.isOwned ? currentLevel : 0);
        if (upgradeButton != null)
            upgradeButton.interactable = progressData.isOwned && currentLevel < viewData.MaxLevel;
    }

    public void SetUpgradeRequestedHandler(Action<SkillFrameViewData> handler)
    {
        upgradeRequested = handler;
        BindUpgradeButton();
    }

    void BindUpgradeButton()
    {
        if (upgradeButton == null)
        {
            return;
        }

        upgradeButton.onClick.RemoveListener(HandleUpgradeButtonClicked);
        upgradeButton.onClick.AddListener(HandleUpgradeButtonClicked);
    }

    void UnbindUpgradeButton()
    {
        if (upgradeButton != null)
        {
            upgradeButton.onClick.RemoveListener(HandleUpgradeButtonClicked);
        }
    }

    void HandleUpgradeButtonClicked()
    {
        if (!hasCurrentViewData)
        {
            Debug.LogWarning("[SkillInfo] Cannot request upgrade before skill info is initialized.", this);
            return;
        }

        upgradeRequested?.Invoke(currentViewData);
    }

    void RefreshGoldValue()
    {
        if (gold_Value == null || !hasCurrentViewData)
        {
            return;
        }

        CacheCurrencyManager();
        SubscribeCurrencyEvents();

        int currentGold = currencyManager != null ? currencyManager.Gold : 0;
        int requiredGold = Mathf.Max(0, currentViewData.UpgradeGoldCost);
        string color = currentGold >= requiredGold ? "green" : "red";
        gold_Value.text = $"<color={color}>{currentGold}</color> / {requiredGold}";
        CurrencyAmountFeedback.Bind(gold_Value, currencyManager, CurrencyKind.Gold, true);
    }

    void RefreshExpValue()
    {
        if (exp_Value == null || !hasCurrentViewData)
        {
            return;
        }

        int currentExp = currentViewData.ProgressData != null
            ? Mathf.Max(0, currentViewData.ProgressData.exp)
            : 0;
        int requiredExp = Mathf.Max(1, currentViewData.RequiredExp);
        string color = currentExp >= requiredExp ? "green" : "red";
        exp_Value.text = currentViewData.ProgressData?.isOwned == true
            ? $"<color={color}>{currentExp}</color> / {requiredExp}"
            : SkillUnlockText.StoredPieces(currentExp);
    }

    void HandleGoldChanged(int _)
    {
        RefreshGoldValue();
        RefreshCurrentStats();
    }

    void RefreshStats(SkillDefinitionSO skillDefinition, ISkillStatDisplayProvider statDisplayProvider)
    {
        int dataCount = skillDefinition.StatDisplays != null ? skillDefinition.StatDisplays.Count : 0;
        int frameCount = skillStats != null ? skillStats.Length : 0;
        bool canUpgrade = CanUpgradeCurrentSkill();
        int nextLevel = GetCurrentLevel() + 1;

        for (int index = 0; index < frameCount; index++)
        {
            SkillStat skillStat = skillStats[index];
            if (skillStat == null)
            {
                continue;
            }

            skillStat.Hide();

            if (index >= dataCount)
            {
                continue;
            }

            SkillStatDisplayData statData = skillDefinition.StatDisplays[index];
            SkillStatValueData valueData = statData.Value;
            if (statDisplayProvider != null &&
                statDisplayProvider.TryGetSkillStatValue(statData.StatType, out SkillStatValueData runtimeValue))
            {
                valueData = runtimeValue;
            }

            string nextValueText = null;
            if (canUpgrade &&
                TryGetMilestoneStatDelta(
                    skillDefinition,
                    nextLevel,
                    statData.StatType,
                    valueData,
                    out SkillStatValueData deltaValue))
            {
                nextValueText = FormatStatDelta(deltaValue);
            }

            skillStat.Refresh(
                GetLocalizedString(statData.StatName),
                FormatStatValue(valueData),
                nextValueText);
        }
    }

    void RefreshCurrentStats()
    {
        if (!hasCurrentViewData || currentViewData.SkillDefinition == null)
        {
            return;
        }

        RefreshStats(currentViewData.SkillDefinition, currentViewData.StatDisplayProvider);
    }

    void RefreshMilestones(SkillDefinitionSO skillDefinition, int currentLevel)
    {
        int dataCount = skillDefinition.Milestones != null ? skillDefinition.Milestones.Count : 0;
        int frameCount = skillInfo_Milestones != null ? skillInfo_Milestones.Length : 0;

        for (int index = 0; index < frameCount; index++)
        {
            SkillInfo_Milestone milestoneFrame = skillInfo_Milestones[index];
            if (milestoneFrame == null)
            {
                continue;
            }

            if (index >= dataCount)
            {
                milestoneFrame.gameObject.SetActive(false);
                continue;
            }

            SkillMilestoneDefinition milestone = skillDefinition.Milestones[index];
            milestoneFrame.Refresh(
                milestone,
                currentLevel,
                GetLocalizedString(milestone.Description));
        }
    }

    static string GetLocalizedString(TraitLocalizationEntry entry)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return entry.Key;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(
            entry.TableKey,
            entry.Key);
    }

    static string FormatStatValue(SkillStatValueData valueData)
    {
        string valueText = FormatNumber(valueData.Value, valueData.DecimalPlaces);

        switch (valueData.Format)
        {
            case SkillStatValueFormat.SignedNumber:
                return AddSign(valueData.Value, valueText);
            case SkillStatValueFormat.Percent:
                return FormatLocalizedStatValue("skill_stat.format.percent", valueText);
            case SkillStatValueFormat.SignedPercent:
                return FormatLocalizedStatValue("skill_stat.format.percent", AddSign(valueData.Value, valueText));
            case SkillStatValueFormat.Seconds:
                return FormatLocalizedStatValue("skill_stat.format.seconds", valueText);
            case SkillStatValueFormat.Count:
                return FormatLocalizedStatValue("skill_stat.format.count", valueText);
            default:
                return valueText;
        }
    }

    static string FormatStatDelta(SkillStatValueData valueData)
    {
        string valueText = FormatNumber(valueData.Value, valueData.DecimalPlaces);

        switch (valueData.Format)
        {
            case SkillStatValueFormat.Percent:
            case SkillStatValueFormat.SignedPercent:
                return FormatLocalizedStatValue("skill_stat.format.percent", AddSign(valueData.Value, valueText));
            case SkillStatValueFormat.Seconds:
                return FormatLocalizedStatValue("skill_stat.format.seconds", AddSign(valueData.Value, valueText));
            default:
                return AddSign(valueData.Value, valueText);
        }
    }

    bool CanUpgradeCurrentSkill()
    {
        if (!hasCurrentViewData || currentViewData.ProgressData == null)
        {
            return false;
        }

        SkillProgressData progressData = currentViewData.ProgressData;
        int currentLevel = Mathf.Max(0, progressData.level);
        int maxLevel = Mathf.Max(1, currentViewData.MaxLevel);
        int currentExp = Mathf.Max(0, progressData.exp);
        int requiredExp = Mathf.Max(1, currentViewData.RequiredExp);
        CacheCurrencyManager();
        int currentGold = currencyManager != null ? currencyManager.Gold : 0;
        int requiredGold = Mathf.Max(0, currentViewData.UpgradeGoldCost);

        return progressData.isOwned &&
            currentLevel < maxLevel &&
            currentExp >= requiredExp &&
            currentGold >= requiredGold;
    }

    int GetCurrentLevel()
    {
        return currentViewData.ProgressData != null
            ? Mathf.Max(0, currentViewData.ProgressData.level)
            : 0;
    }

    static bool TryGetMilestoneStatDelta(
        SkillDefinitionSO skillDefinition,
        int unlockLevel,
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData totalDelta)
    {
        totalDelta = default;
        if (skillDefinition?.Milestones == null)
        {
            return false;
        }

        bool hasDelta = false;
        float totalValue = 0f;
        SkillStatValueData lastDelta = default;
        foreach (SkillMilestoneDefinition milestone in skillDefinition.Milestones)
        {
            if (milestone == null ||
                milestone.UnlockLevel != unlockLevel ||
                milestone.Effect == null ||
                !milestone.Effect.TryGetStatPreviewDelta(statType, currentValue, out SkillStatValueData deltaValue))
            {
                continue;
            }

            hasDelta = true;
            totalValue += deltaValue.Value;
            lastDelta = deltaValue;
        }

        if (!hasDelta)
        {
            return false;
        }

        totalDelta = new SkillStatValueData(lastDelta.Format, totalValue, lastDelta.DecimalPlaces);
        return true;
    }

    static string FormatLocalizedStatValue(string key, string valueText)
    {
        if (string.IsNullOrEmpty(key))
        {
            return valueText;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(
            "SkillStat",
            key,
            new object[] { valueText });
    }

    static string FormatNumber(float value, int decimalPlaces)
    {
        int safeDecimalPlaces = Mathf.Max(0, decimalPlaces);
        if (safeDecimalPlaces == 0)
        {
            return Mathf.RoundToInt(value).ToString();
        }

        return value.ToString($"F{safeDecimalPlaces}", ProjectSLocalization.CultureFor());
    }

    static string AddSign(float value, string valueText)
    {
        return value > 0f ? $"+{valueText}" : valueText;
    }

    void CacheCurrencyManager()
    {
        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }
    }

    void SubscribeCurrencyEvents()
    {
        if (currencyManager == null)
        {
            return;
        }

        currencyManager.GoldChanged -= HandleGoldChanged;
        currencyManager.GoldChanged += HandleGoldChanged;
    }

    void UnsubscribeCurrencyEvents()
    {
        if (currencyManager != null)
        {
            currencyManager.GoldChanged -= HandleGoldChanged;
        }
    }
}
