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
    public Button upgradeButton;

    public void Refresh(SkillFrameViewData viewData)
    {
        SkillDefinitionSO skillDefinition = viewData.SkillDefinition;
        SkillProgressData progressData = viewData.ProgressData;
        if (skillDefinition == null || progressData == null)
        {
            return;
        }

        int currentLevel = Mathf.Max(1, progressData.level);

        if (skill_Name != null)
        {
            skill_Name.text = GetLocalizedString(skillDefinition.DisplayName);
        }

        if (skill_LV != null)
        {
            skill_LV.text = $"LV.{currentLevel}";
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
            skill_Desc.text = GetLocalizedString(skillDefinition.AcquirePresentation.Description);
        }

        if (gold_Value != null)
        {
            gold_Value.text = viewData.UpgradeGoldCost.ToString();
        }

        RefreshStats(skillDefinition);
        RefreshMilestones(skillDefinition, currentLevel);
    }

    void RefreshStats(SkillDefinitionSO skillDefinition)
    {
        int dataCount = skillDefinition.StatDisplays != null ? skillDefinition.StatDisplays.Count : 0;
        int frameCount = skillStats != null ? skillStats.Length : 0;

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
            skillStat.Refresh(
                GetLocalizedString(statData.StatName),
                FormatStatValue(statData.Value));
        }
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

        return value.ToString($"F{safeDecimalPlaces}");
    }

    static string AddSign(float value, string valueText)
    {
        return value > 0f ? $"+{valueText}" : valueText;
    }
}
