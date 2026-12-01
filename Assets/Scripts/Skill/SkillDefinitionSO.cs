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
    [SerializeField] private TraitHighlightValue[] highlightValues;
    [SerializeField] private TraitRank rank;

    public TraitPresentationType PresentationType => presentationType;
    public TraitLocalizationEntry Title => title;
    public TraitLocalizationEntry Description => description;
    public string HighlightValue => highlightValue;
    public IReadOnlyList<TraitHighlightValue> HighlightValues => highlightValues;
    public TraitRank Rank => rank;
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

[Serializable]
public struct SkillStatDisplayData
{
    [SerializeField] private SkillStatType statType;
    [SerializeField] private TraitLocalizationEntry statName;
    [SerializeField] private SkillStatValueData value;

    public SkillStatType StatType => statType;
    public TraitLocalizationEntry StatName => statName;
    public SkillStatValueData Value => value;
}

public enum SkillStatType
{
    Custom,
    AttackPower,
    Penetration,
    Duration,
    Cooldown,
    FireCount,
    ProjectileSpeed,
    DamageInterval,
    Range,
    CriticalDamage,
    AttackSpeed,
    CriticalChance,
    ExplosionDamage,
    AttackPowerEnhance,
    AttackSpeedEnhance,
    CriticalChanceEnhance,
    CriticalDamageEnhance
}

public enum SkillStatValueFormat
{
    Number,
    SignedNumber,
    Percent,
    SignedPercent,
    Seconds,
    Count
}

[Serializable]
public struct SkillStatValueData
{
    [SerializeField] private SkillStatValueFormat format;
    [SerializeField] private float value;
    [SerializeField, Min(0)] private int decimalPlaces;

    public SkillStatValueData(SkillStatValueFormat format, float value, int decimalPlaces = 0)
    {
        this.format = format;
        this.value = value;
        this.decimalPlaces = Mathf.Max(0, decimalPlaces);
    }

    public SkillStatValueFormat Format => format;
    public float Value => value;
    public int DecimalPlaces => decimalPlaces;
}

[Serializable]
public class SkillMilestoneDefinition
{
    [SerializeField, Min(1)] private int unlockLevel = 1;
    [SerializeField] private TraitLocalizationEntry description;
    [SerializeField] private SkillPermanentEffectSO effect;

    public int UnlockLevel => unlockLevel;
    public TraitLocalizationEntry Description => description;
    public SkillPermanentEffectSO Effect => effect;
}

[CreateAssetMenu(
    fileName = "SkillDefinition",
    menuName = "Skill/Skill Definition")]
public class SkillDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    [SerializeField, Min(0)] private int skillId;
    [SerializeField, Min(0)] private int order;
    [FormerlySerializedAs("iconId")]
    [SerializeField] private Sprite icon;
    [FormerlySerializedAs("icon_Color")]
    [SerializeField] private Color iconColor;
    [SerializeField] private TraitLocalizationEntry displayName;

    [Header("Acquire")]
    [SerializeField] private SkillAcquirePresentationData acquirePresentation;

    [Header("Detail")]
    [SerializeField] private TraitLocalizationEntry detailDescription;

    [Header("Permanent Progression")]
    [SerializeField] private bool ownedOnFirstLaunch;
    [SerializeField, Min(0)] private int requiredPlayerLevel;
    [SerializeField] private bool released = true;
    [SerializeField] private List<SkillLevelRequirement> levelRequirements = new();
    [SerializeField] private List<SkillStatDisplayData> statDisplays = new();
    [SerializeField] private List<SkillMilestoneDefinition> milestones = new();

    public int SkillId => skillId;
    public int Order => order;
    public Sprite Icon => icon;
    public Color IconColor => iconColor;
    public TraitLocalizationEntry DisplayName => displayName;
    public SkillAcquirePresentationData AcquirePresentation => acquirePresentation;
    public TraitLocalizationEntry DetailDescription =>
        HasLocalizationEntry(detailDescription) ? detailDescription : acquirePresentation.Description;
    public bool OwnedOnFirstLaunch => ownedOnFirstLaunch;
    public int RequiredPlayerLevel => requiredPlayerLevel > 0
        ? requiredPlayerLevel : PlayerContentAccess.GetSkillRequiredLevel(skillId);
    public bool IsReleased => released && PlayerContentAccess.IsSkillReleased(skillId);
    public IReadOnlyList<SkillLevelRequirement> LevelRequirements => levelRequirements;
    public IReadOnlyList<SkillStatDisplayData> StatDisplays => statDisplays;
    public IReadOnlyList<SkillMilestoneDefinition> Milestones => milestones;

    public int MaxPermanentLevel
    {
        get
        {
            int maxLevel = 10;
            foreach (SkillLevelRequirement requirement in levelRequirements)
            {
                maxLevel = Mathf.Max(maxLevel, requirement.Level);
            }

            return maxLevel;
        }
    }

    public int GetRequiredExpForLevel(int level, int fallbackRequiredExp)
    {
        return GetUpgradeExpCostForLevel(level);
    }

    public int GetUpgradeExpCostForLevel(int level)
    {
        // Operator-published cost (admin "스킬 레벨업 비용" table); the formula is the fallback.
        if (ServerBalanceCache.TryGetSkillUpgradeCost(level, out _, out int publishedExp))
        {
            return publishedExp;
        }

        return Mathf.Max(0, level + 1) * 50;
    }

    public int GetUpgradeGoldCostForLevel(int level, int fallbackGoldCost)
    {
        if (ServerBalanceCache.TryGetSkillUpgradeCost(level, out int publishedGold, out _))
        {
            return publishedGold;
        }

        return Mathf.Max(0, level + 1) * 500;
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
        order = Mathf.Max(0, order);
    }

    static bool HasLocalizationEntry(TraitLocalizationEntry entry)
    {
        return !string.IsNullOrEmpty(entry.TableKey) && !string.IsNullOrEmpty(entry.Key);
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
