using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class HeroCombatPowerFormulaSettings
{
    const float DefaultBoxHpCombatPowerMultiplier = 0.01f;
    const float DefaultCombatPowerDisplayMultiplier = 10f;

    [SerializeField, Min(0f)] private float statPowerMultiplier = 1f;
    [SerializeField, Min(0f)] private float runeGrade1Power = 5f;
    [SerializeField, Min(0f)] private float runeGrade2Power = 10f;
    [SerializeField, Min(0f)] private float runeGrade3Power = 15f;
    [SerializeField, Min(0f)] private float runeGrade4Power = 20f;
    [SerializeField, Min(0f)] private float runeGrade5Power = 25f;
    [SerializeField, Min(0f)] private float runeGrade6Power = 30f;
    [SerializeField, Min(0f)] private float skillLevelPower = 1f;
    [SerializeField, Min(0f)] private float boxHpCombatPowerMultiplier = 0.01f;
    [SerializeField, Min(0f)] private float combatPowerDisplayMultiplier = 10f;

    public float StatPowerMultiplier => Mathf.Max(0f, statPowerMultiplier);
    public float SkillLevelPower => Mathf.Max(0f, skillLevelPower);
    public float BoxHpCombatPowerMultiplier => boxHpCombatPowerMultiplier > 0f
        ? boxHpCombatPowerMultiplier
        : DefaultBoxHpCombatPowerMultiplier;
    public float CombatPowerDisplayMultiplier => combatPowerDisplayMultiplier > 0f
        ? combatPowerDisplayMultiplier
        : DefaultCombatPowerDisplayMultiplier;

    public float GetRuneGradePower(RuneGrade grade)
    {
        return grade switch
        {
            RuneGrade.Grade1 => Mathf.Max(0f, runeGrade1Power),
            RuneGrade.Grade2 => Mathf.Max(0f, runeGrade2Power),
            RuneGrade.Grade3 => Mathf.Max(0f, runeGrade3Power),
            RuneGrade.Grade4 => Mathf.Max(0f, runeGrade4Power),
            RuneGrade.Grade5 => Mathf.Max(0f, runeGrade5Power),
            RuneGrade.Grade6 => Mathf.Max(0f, runeGrade6Power),
            _ => 0f
        };
    }
}

public struct HeroCombatPowerStats
{
    public HeroCombatPowerStats(float attackPower, float attackSpeed, float criticalChance, float criticalDamage)
    {
        AttackPower = Mathf.Max(0f, attackPower);
        AttackSpeed = Mathf.Max(0.01f, attackSpeed);
        CriticalChance = Mathf.Clamp(criticalChance, 0f, 100f);
        CriticalDamage = Mathf.Max(0f, criticalDamage);
    }

    public float AttackPower { get; }
    public float AttackSpeed { get; }
    public float CriticalChance { get; }
    public float CriticalDamage { get; }
}

public struct HeroCombatPowerBreakdown
{
    public HeroCombatPowerBreakdown(
        int totalPower,
        float statPower,
        float runePower,
        float skillPower,
        float boxPower,
        int sharedSkillLevelTotal,
        int sharedSkillMilestoneCount,
        HeroCombatPowerStats finalStats)
    {
        TotalPower = Mathf.Max(0, totalPower);
        StatPower = Mathf.Max(0f, statPower);
        RunePower = Mathf.Max(0f, runePower);
        SkillPower = Mathf.Max(0f, skillPower);
        BoxPower = Mathf.Max(0f, boxPower);
        SharedSkillLevelTotal = Mathf.Max(0, sharedSkillLevelTotal);
        SharedSkillMilestoneCount = Mathf.Max(0, sharedSkillMilestoneCount);
        FinalStats = finalStats;
    }

    public int TotalPower { get; }
    public float StatPower { get; }
    public float RunePower { get; }
    public float SkillPower { get; }
    public float BoxPower { get; }
    public float BaseStatExpectedDps => StatPower;
    public float SkillExpectedDpsContribution => SkillPower;
    public float CombatUtilityValue => BoxPower;
    public float SkillDamageBonusPercent => 0f;
    public int SharedSkillLevelTotal { get; }
    public int SharedSkillMilestoneCount { get; }
    public HeroCombatPowerStats FinalStats { get; }
}

public static class HeroCombatPowerCalculator
{
    static readonly HeroCombatPowerFormulaSettings DefaultFormulaSettings = new HeroCombatPowerFormulaSettings();

    public static HeroCombatPowerBreakdown Calculate(
        HeroData heroData,
        HeroProgressData heroProgressData,
        IEnumerable<RuneData> equippedRunes,
        GlobalStat globalStat,
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        UserSkillCollectionData skillCollectionData,
        BoxProgressManager boxProgressManager,
        HeroCombatPowerFormulaSettings formulaSettings = null)
    {
        if (heroData == null)
        {
            return default;
        }

        formulaSettings ??= DefaultFormulaSettings;

        HeroCombatPowerStats finalStats = CalculateFinalStats(heroData, heroProgressData, null, globalStat);
        float statPower = CalculateStatPower(finalStats) * formulaSettings.StatPowerMultiplier;
        float runePower = CalculateRuneGradePower(equippedRunes, formulaSettings);

        GetSharedSkillProgress(
            skillDefinitions,
            skillCollectionData,
            out int sharedSkillLevelTotal,
            out int sharedSkillMilestoneCount);

        float skillPower = sharedSkillLevelTotal * formulaSettings.SkillLevelPower;
        float boxPower = CalculateBoxPower(boxProgressManager, formulaSettings);
        float rawTotalPower = statPower + runePower + skillPower + boxPower;
        int totalPower = Mathf.RoundToInt(rawTotalPower * formulaSettings.CombatPowerDisplayMultiplier);
        return new HeroCombatPowerBreakdown(
            totalPower,
            statPower,
            runePower,
            skillPower,
            boxPower,
            sharedSkillLevelTotal,
            sharedSkillMilestoneCount,
            finalStats);
    }

    public static HeroCombatPowerStats CalculateFinalStats(
        HeroData heroData,
        HeroProgressData heroProgressData,
        IEnumerable<RuneData> equippedRunes,
        GlobalStat globalStat)
    {
        if (heroData == null)
        {
            return default;
        }

        GetRuneStatModifiers(
            equippedRunes,
            out float attackPowerFlat,
            out float attackPowerPercent,
            out float attackSpeedFlat,
            out float attackSpeedPercent,
            out float criticalChanceFlat,
            out float criticalChancePercent,
            out float criticalDamageFlat,
            out float criticalDamagePercent);

        float baseAttackPower = HeroGrowthStatCalculator.GetAttackPower(heroData, heroProgressData);
        float baseAttackSpeed = heroData.AttackSpeed;
        float baseCriticalChance = heroData.CriticalChance;
        float baseCriticalDamage = heroData.CriticalDamage;

        if (globalStat != null)
        {
            baseAttackPower += globalStat.AttackPower;
            baseAttackSpeed += globalStat.AttackSpeed;
            baseCriticalChance += globalStat.CriticalChance;
            baseCriticalDamage += globalStat.CriticalDamage;
        }

        return new HeroCombatPowerStats(
            ApplyModifier(baseAttackPower, attackPowerFlat, attackPowerPercent),
            ApplyAttackSpeedModifier(baseAttackSpeed, attackSpeedFlat, attackSpeedPercent),
            ApplyModifier(baseCriticalChance, criticalChanceFlat, criticalChancePercent),
            ApplyCriticalDamageModifier(baseCriticalDamage, criticalDamageFlat, criticalDamagePercent));
    }

    public static float CalculateStatPower(HeroCombatPowerStats stats, float skillDamageBonusPercent = 0f)
    {
        float attackSpeedMultiplier = Mathf.Max(0.01f, stats.AttackSpeed) / 100f;
        float skillDamageMultiplier = 1f + Mathf.Max(0f, skillDamageBonusPercent) / 100f;

        return Mathf.Max(0f, stats.AttackPower) *
            attackSpeedMultiplier *
            CalculateExpectedCriticalMultiplier(stats.CriticalChance, stats.CriticalDamage) *
            skillDamageMultiplier;
    }

    static float CalculateRuneGradePower(
        IEnumerable<RuneData> equippedRunes,
        HeroCombatPowerFormulaSettings formulaSettings)
    {
        if (equippedRunes == null || formulaSettings == null)
        {
            return 0f;
        }

        float total = 0f;
        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData == null)
            {
                continue;
            }

            total += formulaSettings.GetRuneGradePower(runeData.Grade);
        }

        return total;
    }

    static float CalculateBoxPower(
        BoxProgressManager boxProgressManager,
        HeroCombatPowerFormulaSettings formulaSettings)
    {
        if (boxProgressManager == null || formulaSettings == null)
        {
            return 0f;
        }

        int boxHpGrowth = Mathf.Max(0, boxProgressManager.MaxHealth - BoxProgressManager.BaseMaxHealth);
        return boxHpGrowth * formulaSettings.BoxHpCombatPowerMultiplier;
    }

    static float CalculateExpectedCriticalMultiplier(float criticalChancePercent, float criticalDamagePercent)
    {
        float criticalChance = Mathf.Clamp01(criticalChancePercent / 100f);
        float criticalDamageMultiplier = Mathf.Max(0f, criticalDamagePercent) / 100f;
        return 1f + criticalChance * Mathf.Max(0f, criticalDamageMultiplier - 1f);
    }

    static void GetRuneStatModifiers(
        IEnumerable<RuneData> equippedRunes,
        out float attackPowerFlat,
        out float attackPowerPercent,
        out float attackSpeedFlat,
        out float attackSpeedPercent,
        out float criticalChanceFlat,
        out float criticalChancePercent,
        out float criticalDamageFlat,
        out float criticalDamagePercent)
    {
        attackPowerFlat = 0f;
        attackPowerPercent = 0f;
        attackSpeedFlat = 0f;
        attackSpeedPercent = 0f;
        criticalChanceFlat = 0f;
        criticalChancePercent = 0f;
        criticalDamageFlat = 0f;
        criticalDamagePercent = 0f;

        if (equippedRunes == null)
        {
            return;
        }

        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData == null || runeData.Effects == null)
            {
                continue;
            }

            foreach (RuneEffect effect in runeData.Effects)
            {
                switch (effect.EffectType)
                {
                    case RuneEffectType.AttackFlat:
                        attackPowerFlat += effect.Value;
                        break;
                    case RuneEffectType.AttackPercent:
                        attackPowerPercent += effect.Value;
                        break;
                    case RuneEffectType.AttackSpeedFlat:
                        attackSpeedFlat += effect.Value;
                        break;
                    case RuneEffectType.AttackSpeedPercent:
                        attackSpeedPercent += effect.Value;
                        break;
                    case RuneEffectType.CriticalChanceFlat:
                        criticalChanceFlat += effect.Value;
                        break;
                    case RuneEffectType.CriticalChancePercent:
                        criticalChancePercent += effect.Value;
                        break;
                    case RuneEffectType.CriticalDamageFlat:
                        criticalDamageFlat += effect.Value;
                        break;
                    case RuneEffectType.CriticalDamagePercent:
                        criticalDamagePercent += effect.Value;
                        break;
                }
            }
        }
    }

    static void GetSharedSkillProgress(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        UserSkillCollectionData skillCollectionData,
        out int sharedSkillLevelTotal,
        out int sharedSkillMilestoneCount)
    {
        sharedSkillLevelTotal = 0;
        sharedSkillMilestoneCount = 0;

        if (skillDefinitions == null || skillCollectionData?.skills == null)
        {
            return;
        }

        foreach (SkillDefinitionSO skillDefinition in skillDefinitions)
        {
            if (skillDefinition == null)
            {
                continue;
            }

            SkillProgressData progressData = FindSkillProgress(skillCollectionData, skillDefinition.SkillId);
            if (progressData == null || !progressData.isOwned)
            {
                continue;
            }

            int level = Mathf.Max(0, progressData.level);
            sharedSkillLevelTotal += level;

            if (skillDefinition.Milestones == null)
            {
                continue;
            }

            foreach (SkillMilestoneDefinition milestone in skillDefinition.Milestones)
            {
                if (milestone != null && level >= milestone.UnlockLevel)
                {
                    sharedSkillMilestoneCount++;
                }
            }
        }
    }

    static SkillProgressData FindSkillProgress(UserSkillCollectionData skillCollectionData, int skillId)
    {
        if (skillCollectionData?.skills == null)
        {
            return null;
        }

        foreach (SkillProgressData progressData in skillCollectionData.skills)
        {
            if (progressData != null && progressData.skillId == skillId)
            {
                return progressData;
            }
        }

        return null;
    }

    static float ApplyModifier(float baseValue, float flatValue, float percentValue)
    {
        return (baseValue + flatValue) * (1f + percentValue / 100f);
    }

    static float ApplyAttackSpeedModifier(float baseValue, float flatValue, float percentValue)
    {
        return baseValue + flatValue + percentValue;
    }

    static float ApplyCriticalDamageModifier(float baseValue, float flatValue, float percentValue)
    {
        return baseValue + flatValue + percentValue;
    }
}
