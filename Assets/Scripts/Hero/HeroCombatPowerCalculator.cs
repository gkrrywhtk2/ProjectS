using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class HeroCombatPowerFormulaSettings
{
    [SerializeField, Min(0f)] private float statPowerMultiplier = 1f;
    [SerializeField] private bool includeRuneStatEffectsInStatPower;
    [SerializeField, Min(0f)] private float runePowerMultiplier = 1f;
    [SerializeField, Min(0f)] private float sharedSkillLevelPower = 1f;
    [SerializeField, Min(0f)] private float sharedSkillMilestonePower;

    public float StatPowerMultiplier => Mathf.Max(0f, statPowerMultiplier);
    public bool IncludeRuneStatEffectsInStatPower => includeRuneStatEffectsInStatPower;
    public float RunePowerMultiplier => Mathf.Max(0f, runePowerMultiplier);
    public float SharedSkillLevelPower => Mathf.Max(0f, sharedSkillLevelPower);
    public float SharedSkillMilestonePower => Mathf.Max(0f, sharedSkillMilestonePower);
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
        float sharedSkillPower,
        float skillDamageBonusPercent,
        int sharedSkillLevelTotal,
        int sharedSkillMilestoneCount,
        HeroCombatPowerStats finalStats)
    {
        TotalPower = Mathf.Max(0, totalPower);
        StatPower = Mathf.Max(0f, statPower);
        RunePower = Mathf.Max(0f, runePower);
        SharedSkillPower = Mathf.Max(0f, sharedSkillPower);
        SkillDamageBonusPercent = Mathf.Max(0f, skillDamageBonusPercent);
        SharedSkillLevelTotal = Mathf.Max(0, sharedSkillLevelTotal);
        SharedSkillMilestoneCount = Mathf.Max(0, sharedSkillMilestoneCount);
        FinalStats = finalStats;
    }

    public int TotalPower { get; }
    public float StatPower { get; }
    public float RunePower { get; }
    public float SharedSkillPower { get; }
    public float SkillDamageBonusPercent { get; }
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
        HeroCombatPowerFormulaSettings formulaSettings = null)
    {
        if (heroData == null)
        {
            return default;
        }

        formulaSettings ??= DefaultFormulaSettings;
        IEnumerable<RuneData> statRunes = formulaSettings.IncludeRuneStatEffectsInStatPower
            ? equippedRunes
            : null;

        HeroCombatPowerStats finalStats = CalculateFinalStats(heroData, heroProgressData, statRunes, globalStat);
        float skillDamageBonusPercent = formulaSettings.IncludeRuneStatEffectsInStatPower
            ? GetRuneSkillDamageBonusPercent(heroData, equippedRunes)
            : 0f;

        float statPower = CalculateStatPower(finalStats, skillDamageBonusPercent) * formulaSettings.StatPowerMultiplier;
        float runePower = GetRuneCombatPowerScore(equippedRunes) * formulaSettings.RunePowerMultiplier;

        GetSharedSkillProgress(
            skillDefinitions,
            skillCollectionData,
            out int sharedSkillLevelTotal,
            out int sharedSkillMilestoneCount);

        float sharedSkillPower =
            sharedSkillLevelTotal * formulaSettings.SharedSkillLevelPower +
            sharedSkillMilestoneCount * formulaSettings.SharedSkillMilestonePower;

        int totalPower = Mathf.RoundToInt(statPower + runePower + sharedSkillPower);
        return new HeroCombatPowerBreakdown(
            totalPower,
            statPower,
            runePower,
            sharedSkillPower,
            skillDamageBonusPercent,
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
        float criticalChance = Mathf.Clamp01(stats.CriticalChance / 100f);
        float criticalDamageMultiplier = Mathf.Max(0f, stats.CriticalDamage) / 100f;
        float expectedCriticalMultiplier = 1f + criticalChance * Mathf.Max(0f, criticalDamageMultiplier - 1f);
        float skillDamageMultiplier = 1f + Mathf.Max(0f, skillDamageBonusPercent) / 100f;

        return Mathf.Max(0f, stats.AttackPower) *
            attackSpeedMultiplier *
            expectedCriticalMultiplier *
            skillDamageMultiplier;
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

    static float GetRuneSkillDamageBonusPercent(HeroData heroData, IEnumerable<RuneData> equippedRunes)
    {
        if (equippedRunes == null)
        {
            return 0f;
        }

        float allSkillDamageBonusPercent = 0f;
        float startingSkillSpecificBonusPercent = 0f;
        int startingSkillCount = heroData != null && heroData.StartingSkills != null ? heroData.StartingSkills.Count : 0;

        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData == null || runeData.Effects == null)
            {
                continue;
            }

            foreach (RuneEffect effect in runeData.Effects)
            {
                if (effect.EffectType == RuneEffectType.AllSkillDamagePercent)
                {
                    allSkillDamageBonusPercent += effect.Value;
                    continue;
                }

                if (effect.EffectType != RuneEffectType.SkillDamagePercent || startingSkillCount <= 0)
                {
                    continue;
                }

                for (int index = 0; index < startingSkillCount; index++)
                {
                    if (heroData.StartingSkills[index].SkillId == effect.SkillId)
                    {
                        startingSkillSpecificBonusPercent += effect.Value;
                        break;
                    }
                }
            }
        }

        return allSkillDamageBonusPercent + startingSkillSpecificBonusPercent;
    }

    static int GetRuneCombatPowerScore(IEnumerable<RuneData> equippedRunes)
    {
        if (equippedRunes == null)
        {
            return 0;
        }

        int total = 0;
        foreach (RuneData runeData in equippedRunes)
        {
            if (runeData != null)
            {
                total += runeData.CombatPowerScore;
            }
        }

        return total;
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
