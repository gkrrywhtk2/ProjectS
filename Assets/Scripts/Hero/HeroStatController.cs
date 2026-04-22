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
    }

    [Header("References")]
    [SerializeField] private BaseHeroStatus baseHeroStatus;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private BulletManager bulletManager;

    [Header("Runtime Modifiers")]
    [SerializeField] private List<HeroStatModifier> modifiers = new();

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

        RecalculateStats();
    }

    private void OnDisable()
    {
        if (baseHeroStatus != null)
        {
            baseHeroStatus.StatusChanged -= RecalculateStats;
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

        float finalAttackPower = ApplyModifier(baseHeroStatus.BaseAttackPower, attackPowerFlat, attackPowerPercent);
        float finalAttackSpeed = ApplyModifier(baseHeroStatus.AttackSpeed, attackSpeedFlat, attackSpeedPercent);
        float finalCriticalChance = ApplyModifier(baseHeroStatus.CriticalChance, criticalChanceFlat, criticalChancePercent);
        float finalCriticalDamage = ApplyModifier(baseHeroStatus.CriticalDamage, criticalDamageFlat, criticalDamagePercent);

        heroFinalStatus.ApplyStats(
            finalAttackPower,
            finalAttackSpeed,
            Mathf.Clamp(finalCriticalChance, 0f, 100f),
            Mathf.Max(0f, finalCriticalDamage));

        if (bulletManager != null)
        {
            bulletManager.SetAttackSpeedMultiplier(heroFinalStatus.AttackSpeedMultiplier);
        }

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

        if (bulletManager == null)
        {
            bulletManager = GetComponentInChildren<BulletManager>(true);
        }
    }

    private static float ApplyModifier(float baseValue, float flatValue, float percentValue)
    {
        float adjustedValue = baseValue + flatValue;
        return adjustedValue * (1f + (percentValue / 100f));
    }

    private void NotifyLoadingFlag()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        PlayLoading.ReportFlag(PlayLoading.HeroStatsAppliedFlag);
    }
}
