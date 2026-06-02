using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public struct SkillAcquirePresentationData
{
    [SerializeField] private TraitPresentationType presentationType;
    [SerializeField] private TraitLocalizationEntry title;
    [SerializeField] private TraitLocalizationEntry description;
    [SerializeField] private string highlightValue;

    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
}

[Serializable]
public struct SkillLevelRequirement
{
    [SerializeField, Min(1)] private int level;
    [SerializeField, Min(1)] private int requiredExp;
    [SerializeField, Min(0)] private int upgradeGoldCost;

    public int Level => level;
    public int RequiredExp => requiredExp;
    public int UpgradeGoldCost => upgradeGoldCost;
}

[CreateAssetMenu(
    fileName = "SkillDefinition",
    menuName = "Skill/Skill Definition")]
public class SkillDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    [SerializeField, Min(0)] private int skillId;
    [FormerlySerializedAs("iconId")]
    [SerializeField] private Sprite icon;
    [FormerlySerializedAs("icon_Color")]
    [SerializeField] private Color iconColor;
    [SerializeField] private TraitLocalizationEntry displayName;

    [Header("Acquire")]
    [SerializeField] private SkillAcquirePresentationData acquirePresentation;

    [Header("Permanent Progression")]
    [SerializeField] private List<SkillLevelRequirement> levelRequirements = new();

    public int SkillId => skillId;
    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitLocalizationEntry DisplayName => displayName;
    public SkillAcquirePresentationData AcquirePresentation => acquirePresentation;
    public IReadOnlyList<SkillLevelRequirement> LevelRequirements => levelRequirements;

    public int MaxPermanentLevel
    {
        get
        {
            int maxLevel = 1;
            foreach (SkillLevelRequirement requirement in levelRequirements)
            {
                maxLevel = Mathf.Max(maxLevel, requirement.Level);
            }

            return maxLevel;
        }
    }

    public int GetRequiredExpForLevel(int level, int fallbackRequiredExp)
    {
        SkillLevelRequirement requirement = FindLevelRequirement(level);
        return requirement.Level > 0
            ? requirement.RequiredExp
            : Mathf.Max(1, fallbackRequiredExp);
    }

    public int GetUpgradeGoldCostForLevel(int level, int fallbackGoldCost)
    {
        SkillLevelRequirement requirement = FindLevelRequirement(level);
        return requirement.Level > 0
            ? requirement.UpgradeGoldCost
            : Mathf.Max(0, fallbackGoldCost);
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
    }

    SkillLevelRequirement FindLevelRequirement(int level)
    {
        if (levelRequirements == null)
        {
            return default;
        }

        foreach (SkillLevelRequirement requirement in levelRequirements)
        {
            if (requirement.Level == level)
            {
                return requirement;
            }
        }

        return default;
    }
}
