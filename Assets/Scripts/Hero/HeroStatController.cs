using System;
using System.Collections.Generic;
using UnityEngine;

public class HeroStatController : MonoBehaviour
{
    [Serializable]
    public class HeroStatModifier
    {
        [SerializeField] private string sourceName = "Modifier";
        [SerializeField] private bool isEnabled = true;

        [Header("Attack Power")]
        [SerializeField] private float attackPowerFlat;
        [SerializeField] private float attackPowerPercent;

        [Header("Attack Speed")]
        [SerializeField] private float attackSpeedFlat;
        [SerializeField] private float attackSpeedPercent;

        [Header("Critical Chance")]
        [SerializeField] private float criticalChanceFlat;
        [SerializeField] private float criticalChancePercent;

        [Header("Critical Damage")]
        [SerializeField] private float criticalDamageFlat;
        [SerializeField] private float criticalDamagePercent;

        public string SourceName => sourceName;
        public bool IsEnabled
        {
            get => isEnabled;
            set => isEnabled = value;
        }

        public float AttackPowerFlat => attackPowerFlat;
        public float AttackPowerPercent => attackPowerPercent;
        public float AttackSpeedFlat => attackSpeedFlat;
        public float AttackSpeedPercent => attackSpeedPercent;
        public float CriticalChanceFlat => criticalChanceFlat;
        public float CriticalChancePercent => criticalChancePercent;
        public float CriticalDamageFlat => criticalDamageFlat;
        public float CriticalDamagePercent => criticalDamagePercent;

        public HeroStatModifier()
        {
        }

        public HeroStatModifier(
            string sourceName,
            float attackPowerFlat,
            float attackPowerPercent,
            float attackSpeedFlat,
            float attackSpeedPercent,
            float criticalChanceFlat,
            float criticalChancePercent,
            float criticalDamageFlat,
            float criticalDamagePercent)
        {
            this.sourceName = sourceName;
            this.isEnabled = true;
            this.attackPowerFlat = attackPowerFlat;
            this.attackPowerPercent = attackPowerPercent;
            this.attackSpeedFlat = attackSpeedFlat;
            this.attackSpeedPercent = attackSpeedPercent;
            this.criticalChanceFlat = criticalChanceFlat;
            this.criticalChancePercent = criticalChancePercent;
            this.criticalDamageFlat = criticalDamageFlat;
            this.criticalDamagePercent = criticalDamagePercent;
        }

        public void SetValues(
            float newAttackPowerFlat,
            float newAttackPowerPercent,
            float newAttackSpeedFlat,
            float newAttackSpeedPercent,
            float newCriticalChanceFlat,
            float newCriticalChancePercent,
            float newCriticalDamageFlat,
            float newCriticalDamagePercent)
        {
            attackPowerFlat = newAttackPowerFlat;
            attackPowerPercent = newAttackPowerPercent;
            attackSpeedFlat = newAttackSpeedFlat;
            attackSpeedPercent = newAttackSpeedPercent;
            criticalChanceFlat = newCriticalChanceFlat;
            criticalChancePercent = newCriticalChancePercent;
            criticalDamageFlat = newCriticalDamageFlat;
            criticalDamagePercent = newCriticalDamagePercent;
        }
    }

    [Header("References")]
    [SerializeField] private BaseHeroStatus baseHeroStatus;
    [SerializeField] private GlobalStat globalStat;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private RuneEffectProvider runeEffectProvider;
    [SerializeField] private RuneManager runeManager;

    [Header("Runtime Modifiers")]
    [SerializeField] private List<HeroStatModifier> modifiers = new();
    bool trainingStats;
    float trainingAttackPower, trainingAttackSpeed;

    public void ConfigureTrainingStats(bool enabled, float attackPower = 10f, float attackSpeed = 100f)
    {
        trainingStats = enabled;
        trainingAttackPower = attackPower; trainingAttackSpeed = attackSpeed;
        RecalculateStats();
    }

    private void Reset()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();

        if (baseHeroStatus != null)
        {
            baseHeroStatus.StatusChanged += RecalculateStats;
        }

        if (globalStat != null)
        {
            globalStat.StatusChanged += RecalculateStats;
        }

        if (runeManager != null)
        {
            runeManager.RuneEquipmentChanged += HandleRuneEquipmentChanged;
        }

        RecalculateStats();
    }

    private void OnDisable()
    {
        if (baseHeroStatus != null)
        {
            baseHeroStatus.StatusChanged -= RecalculateStats;
        }

        if (globalStat != null)
        {
            globalStat.StatusChanged -= RecalculateStats;
        }

        if (runeManager != null)
        {
            runeManager.RuneEquipmentChanged -= HandleRuneEquipmentChanged;
        }
    }

    private void OnValidate()
    {
        CacheReferences();

        if (!Application.isPlaying)
        {
            RecalculateStats();
        }
    }

    public void RecalculateStats()
    {
        if (baseHeroStatus == null || heroFinalStatus == null)
        {
            return;
        }
        if (trainingStats)
        {
            heroFinalStatus.ApplyStats(trainingAttackPower, trainingAttackSpeed, 0f, 150f);
            return;
        }

        float attackPowerFlat = 0f;
        float attackPowerPercent = 0f;
        float attackSpeedFlat = 0f;
        float attackSpeedPercent = 0f;
        float criticalChanceFlat = 0f;
        float criticalChancePercent = 0f;
        float criticalDamageFlat = 0f;
        float criticalDamagePercent = 0f;

        foreach (HeroStatModifier modifier in modifiers)
        {
            if (modifier == null || !modifier.IsEnabled)
            {
                continue;
            }

            attackPowerFlat += modifier.AttackPowerFlat;
            attackPowerPercent += modifier.AttackPowerPercent;
            attackSpeedFlat += modifier.AttackSpeedFlat;
            attackSpeedPercent += modifier.AttackSpeedPercent;
            criticalChanceFlat += modifier.CriticalChanceFlat;
            criticalChancePercent += modifier.CriticalChancePercent;
            criticalDamageFlat += modifier.CriticalDamageFlat;
            criticalDamagePercent += modifier.CriticalDamagePercent;
        }

        AddRuneStatModifiers(
            ref attackPowerFlat,
            ref attackPowerPercent,
            ref attackSpeedFlat,
            ref attackSpeedPercent,
            ref criticalChanceFlat,
            ref criticalChancePercent,
            ref criticalDamageFlat,
            ref criticalDamagePercent);

        float baseAttackPower = baseHeroStatus.BaseAttackPower + (globalStat != null ? globalStat.AttackPower : 0f);
        float baseAttackSpeed = baseHeroStatus.AttackSpeed + (globalStat != null ? globalStat.AttackSpeed : 0f);
        float baseCriticalChance = baseHeroStatus.CriticalChance + (globalStat != null ? globalStat.CriticalChance : 0f);
        float baseCriticalDamage = baseHeroStatus.CriticalDamage + (globalStat != null ? globalStat.CriticalDamage : 0f);

        float finalAttackPower = ApplyModifier(baseAttackPower, attackPowerFlat, attackPowerPercent);
        float finalAttackSpeed = ApplyAttackSpeedModifier(baseAttackSpeed, attackSpeedFlat, attackSpeedPercent);
        float finalCriticalChance = ApplyModifier(baseCriticalChance, criticalChanceFlat, criticalChancePercent);
        float finalCriticalDamage = ApplyCriticalDamageModifier(baseCriticalDamage, criticalDamageFlat, criticalDamagePercent);

        heroFinalStatus.ApplyStats(
            finalAttackPower,
            finalAttackSpeed,
            Mathf.Clamp(finalCriticalChance, 0f, 100f),
            Mathf.Max(0f, finalCriticalDamage));

        NotifyLoadingFlag();
    }

    public void SetModifierEnabled(string sourceName, bool isEnabled)
    {
        if (string.IsNullOrWhiteSpace(sourceName))
        {
            return;
        }

        bool hasChanged = false;

        foreach (HeroStatModifier modifier in modifiers)
        {
            if (modifier == null || !string.Equals(modifier.SourceName, sourceName, StringComparison.Ordinal))
            {
                continue;
            }

            if (modifier.IsEnabled == isEnabled)
            {
                continue;
            }

            modifier.IsEnabled = isEnabled;
            hasChanged = true;
        }

        if (hasChanged)
        {
            RecalculateStats();
        }
    }

    public void AddOrUpdateRuntimeModifier(
        string sourceName,
        float attackPowerFlat = 0f,
        float attackPowerPercent = 0f,
        float attackSpeedFlat = 0f,
        float attackSpeedPercent = 0f,
        float criticalChanceFlat = 0f,
        float criticalChancePercent = 0f,
        float criticalDamageFlat = 0f,
        float criticalDamagePercent = 0f)
    {
        if (string.IsNullOrWhiteSpace(sourceName))
        {
            return;
        }

        if (modifiers == null)
        {
            modifiers = new List<HeroStatModifier>();
        }

        HeroStatModifier existingModifier = FindModifier(sourceName);
        if (existingModifier != null)
        {
            existingModifier.IsEnabled = true;
            existingModifier.SetValues(
                attackPowerFlat,
                attackPowerPercent,
                attackSpeedFlat,
                attackSpeedPercent,
                criticalChanceFlat,
                criticalChancePercent,
                criticalDamageFlat,
                criticalDamagePercent);
        }
        else
        {
            modifiers.Add(new HeroStatModifier(
                sourceName,
                attackPowerFlat,
                attackPowerPercent,
                attackSpeedFlat,
                attackSpeedPercent,
                criticalChanceFlat,
                criticalChancePercent,
                criticalDamageFlat,
                criticalDamagePercent));
        }

        RecalculateStats();
    }

    public void RemoveRuntimeModifier(string sourceName)
    {
        if (string.IsNullOrWhiteSpace(sourceName) || modifiers == null)
        {
            return;
        }

        for (int index = modifiers.Count - 1; index >= 0; index--)
        {
            HeroStatModifier modifier = modifiers[index];
            if (modifier != null && string.Equals(modifier.SourceName, sourceName, StringComparison.Ordinal))
            {
                modifiers.RemoveAt(index);
            }
        }

        RecalculateStats();
    }

    HeroStatModifier FindModifier(string sourceName)
    {
        if (modifiers == null)
        {
            return null;
        }

        foreach (HeroStatModifier modifier in modifiers)
        {
            if (modifier != null && string.Equals(modifier.SourceName, sourceName, StringComparison.Ordinal))
            {
                return modifier;
            }
        }

        return null;
    }

    private void CacheReferences()
    {
        if (baseHeroStatus == null)
        {
            baseHeroStatus = GetComponent<BaseHeroStatus>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = GetComponent<HeroFinalStatus>();
        }

        if (globalStat == null)
        {
            globalStat = GetComponent<GlobalStat>();
        }

        if (globalStat == null)
        {
            globalStat = FindFirstObjectByType<GlobalStat>();
        }

        if (runeEffectProvider == null)
        {
            runeEffectProvider = FindFirstObjectByType<RuneEffectProvider>();
        }

        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }
    }

    private static float ApplyModifier(float baseValue, float flatValue, float percentValue)
    {
        float adjustedValue = baseValue + flatValue;
        return adjustedValue * (1f + (percentValue / 100f));
    }

    private static float ApplyAttackSpeedModifier(float baseValue, float flatValue, float percentValue)
    {
        // Attack speed is stored as a percent stat, so percent bonuses add percentage points.
        return baseValue + flatValue + percentValue;
    }

    private static float ApplyCriticalDamageModifier(float baseValue, float flatValue, float percentValue)
    {
        // Critical damage is stored as a percent stat, so percent bonuses add percentage points.
        return baseValue + flatValue + percentValue;
    }

    private void NotifyLoadingFlag()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        PlayLoading.ReportFlag(PlayLoading.HeroStatsAppliedFlag);
    }

    private void AddRuneStatModifiers(
        ref float attackPowerFlat,
        ref float attackPowerPercent,
        ref float attackSpeedFlat,
        ref float attackSpeedPercent,
        ref float criticalChanceFlat,
        ref float criticalChancePercent,
        ref float criticalDamageFlat,
        ref float criticalDamagePercent)
    {
        if (runeEffectProvider == null)
        {
            return;
        }

        attackPowerFlat += runeEffectProvider.GetFlat(RuneEffectType.AttackFlat);
        attackPowerPercent += runeEffectProvider.GetPercent(RuneEffectType.AttackPercent);
        attackSpeedFlat += runeEffectProvider.GetFlat(RuneEffectType.AttackSpeedFlat);
        attackSpeedPercent += runeEffectProvider.GetPercent(RuneEffectType.AttackSpeedPercent);
        criticalChanceFlat += runeEffectProvider.GetFlat(RuneEffectType.CriticalChanceFlat);
        criticalChancePercent += runeEffectProvider.GetPercent(RuneEffectType.CriticalChancePercent);
        criticalDamageFlat += runeEffectProvider.GetFlat(RuneEffectType.CriticalDamageFlat);
        criticalDamagePercent += runeEffectProvider.GetPercent(RuneEffectType.CriticalDamagePercent);
    }

    private void HandleRuneEquipmentChanged(string heroId)
    {
        if (runeEffectProvider == null || string.IsNullOrWhiteSpace(heroId))
        {
            RecalculateStats();
            return;
        }

        if (string.Equals(runeEffectProvider.CurrentHeroId, heroId, StringComparison.Ordinal))
        {
            RecalculateStats();
        }
    }
}
