using System;
using UnityEngine;

public class GlobalStat : MonoBehaviour
{
    [Header("Base Global Stats")]
    [SerializeField] private float baseAttackPower;
    [SerializeField] private float baseAttackSpeed;
    [SerializeField, Range(0f, 100f)] private float baseCriticalChance;
    [SerializeField] private float baseCriticalDamage;

    [Header("Permanent Global Stat Bonuses")]
    [SerializeField] private float permanentAttackPowerBonus;
    [SerializeField] private float permanentAttackSpeedBonus;
    [SerializeField, Range(0f, 100f)] private float permanentCriticalChanceBonus;
    [SerializeField] private float permanentCriticalDamageBonus;

    [Header("Runtime Global Stats")]
    [SerializeField] private float runtimeAttackPower;
    [SerializeField] private float runtimeAttackSpeed;
    [SerializeField, Range(0f, 100f)] private float runtimeCriticalChance;
    [SerializeField] private float runtimeCriticalDamage;

    public event Action StatusChanged;

    public float AttackPower => RuntimeAttackPower;
    public float AttackSpeed => RuntimeAttackSpeed;
    public float CriticalChance => RuntimeCriticalChance;
    public float CriticalDamage => RuntimeCriticalDamage;

    public float BaseAttackPower => Mathf.Max(0f, baseAttackPower);
    public float BaseAttackSpeed => Mathf.Max(0f, baseAttackSpeed);
    public float BaseCriticalChance => Mathf.Clamp(baseCriticalChance, 0f, 100f);
    public float BaseCriticalDamage => Mathf.Max(0f, baseCriticalDamage);

    public float PermanentAttackPowerBonus => Mathf.Max(0f, permanentAttackPowerBonus);
    public float PermanentAttackSpeedBonus => Mathf.Max(0f, permanentAttackSpeedBonus);
    public float PermanentCriticalChanceBonus => Mathf.Clamp(permanentCriticalChanceBonus, 0f, 100f);
    public float PermanentCriticalDamageBonus => Mathf.Max(0f, permanentCriticalDamageBonus);

    public float RuntimeAttackPower => Mathf.Max(0f, runtimeAttackPower);
    public float RuntimeAttackSpeed => Mathf.Max(0f, runtimeAttackSpeed);
    public float RuntimeCriticalChance => Mathf.Clamp(runtimeCriticalChance, 0f, 100f);
    public float RuntimeCriticalDamage => Mathf.Max(0f, runtimeCriticalDamage);

    public void SetStats(float newAttackPower, float newAttackSpeed, float newCriticalChance, float newCriticalDamage)
    {
        SetBaseStats(newAttackPower, newAttackSpeed, newCriticalChance, newCriticalDamage);
    }

    public void AddStats(float attackPowerAmount, float attackSpeedAmount, float criticalChanceAmount, float criticalDamageAmount)
    {
        AddBaseStats(attackPowerAmount, attackSpeedAmount, criticalChanceAmount, criticalDamageAmount);
    }

    public void SetBaseStats(
        float newAttackPower,
        float newAttackSpeed,
        float newCriticalChance,
        float newCriticalDamage,
        bool resetRuntimeStats = true)
    {
        baseAttackPower = Mathf.Max(0f, newAttackPower);
        baseAttackSpeed = Mathf.Max(0f, newAttackSpeed);
        baseCriticalChance = Mathf.Clamp(newCriticalChance, 0f, 100f);
        baseCriticalDamage = Mathf.Max(0f, newCriticalDamage);

        if (resetRuntimeStats)
        {
            ResetRuntimeStatsToBase();
            return;
        }

        NotifyStatusChanged();
    }

    public void AddBaseStats(
        float attackPowerAmount,
        float attackSpeedAmount,
        float criticalChanceAmount,
        float criticalDamageAmount,
        bool resetRuntimeStats = true)
    {
        SetBaseStats(
            baseAttackPower + attackPowerAmount,
            baseAttackSpeed + attackSpeedAmount,
            baseCriticalChance + criticalChanceAmount,
            baseCriticalDamage + criticalDamageAmount,
            resetRuntimeStats);
    }

    public void ResetRuntimeStatsToBase()
    {
        SetRuntimeStats(
            BaseAttackPower + PermanentAttackPowerBonus,
            BaseAttackSpeed + PermanentAttackSpeedBonus,
            BaseCriticalChance + PermanentCriticalChanceBonus,
            BaseCriticalDamage + PermanentCriticalDamageBonus);
    }

    public void ResetPermanentBonusStats()
    {
        permanentAttackPowerBonus = 0f;
        permanentAttackSpeedBonus = 0f;
        permanentCriticalChanceBonus = 0f;
        permanentCriticalDamageBonus = 0f;
        ResetRuntimeStatsToBase();
    }

    public void AddPermanentBonusStats(float attackPowerAmount, float attackSpeedAmount, float criticalChanceAmount, float criticalDamageAmount)
    {
        permanentAttackPowerBonus = Mathf.Max(0f, permanentAttackPowerBonus + attackPowerAmount);
        permanentAttackSpeedBonus = Mathf.Max(0f, permanentAttackSpeedBonus + attackSpeedAmount);
        permanentCriticalChanceBonus = Mathf.Clamp(permanentCriticalChanceBonus + criticalChanceAmount, 0f, 100f);
        permanentCriticalDamageBonus = Mathf.Max(0f, permanentCriticalDamageBonus + criticalDamageAmount);
        ResetRuntimeStatsToBase();
    }

    public void SetRuntimeStats(float newAttackPower, float newAttackSpeed, float newCriticalChance, float newCriticalDamage)
    {
        runtimeAttackPower = Mathf.Max(0f, newAttackPower);
        runtimeAttackSpeed = Mathf.Max(0f, newAttackSpeed);
        runtimeCriticalChance = Mathf.Clamp(newCriticalChance, 0f, 100f);
        runtimeCriticalDamage = Mathf.Max(0f, newCriticalDamage);
        NotifyStatusChanged();
    }

    public void AddRuntimeStats(float attackPowerAmount, float attackSpeedAmount, float criticalChanceAmount, float criticalDamageAmount)
    {
        SetRuntimeStats(
            runtimeAttackPower + attackPowerAmount,
            runtimeAttackSpeed + attackSpeedAmount,
            runtimeCriticalChance + criticalChanceAmount,
            runtimeCriticalDamage + criticalDamageAmount);
    }

    void Awake()
    {
        ResetRuntimeStatsToBase();
    }

    void OnValidate()
    {
        baseAttackPower = Mathf.Max(0f, baseAttackPower);
        baseAttackSpeed = Mathf.Max(0f, baseAttackSpeed);
        baseCriticalChance = Mathf.Clamp(baseCriticalChance, 0f, 100f);
        baseCriticalDamage = Mathf.Max(0f, baseCriticalDamage);
        permanentAttackPowerBonus = Mathf.Max(0f, permanentAttackPowerBonus);
        permanentAttackSpeedBonus = Mathf.Max(0f, permanentAttackSpeedBonus);
        permanentCriticalChanceBonus = Mathf.Clamp(permanentCriticalChanceBonus, 0f, 100f);
        permanentCriticalDamageBonus = Mathf.Max(0f, permanentCriticalDamageBonus);
        runtimeAttackPower = Mathf.Max(0f, runtimeAttackPower);
        runtimeAttackSpeed = Mathf.Max(0f, runtimeAttackSpeed);
        runtimeCriticalChance = Mathf.Clamp(runtimeCriticalChance, 0f, 100f);
        runtimeCriticalDamage = Mathf.Max(0f, runtimeCriticalDamage);

        if (!Application.isPlaying)
        {
            runtimeAttackPower = baseAttackPower + permanentAttackPowerBonus;
            runtimeAttackSpeed = baseAttackSpeed + permanentAttackSpeedBonus;
            runtimeCriticalChance = Mathf.Clamp(baseCriticalChance + permanentCriticalChanceBonus, 0f, 100f);
            runtimeCriticalDamage = baseCriticalDamage + permanentCriticalDamageBonus;
        }

        NotifyStatusChanged();
    }

    void NotifyStatusChanged()
    {
        StatusChanged?.Invoke();
    }
}
