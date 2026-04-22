using System;
using UnityEngine;

public class HeroFinalStatus : MonoBehaviour
{
    [Header("Final Stats")]
    [SerializeField] private float attackPower = 1f;
    [SerializeField] private float attackSpeed = 100f;
    [SerializeField, Range(0f, 100f)] private float criticalChance = 0f;
    [SerializeField] private float criticalDamage = 150f;

    public event Action StatusChanged;

    public float AttackPower => Mathf.Max(0f, attackPower);
    public float AttackSpeed => Mathf.Max(0.01f, attackSpeed);
    public float CriticalChance => Mathf.Clamp(criticalChance, 0f, 100f);
    public float CriticalDamage => Mathf.Max(0f, criticalDamage);

    // BulletManager expects 1.0 as normal speed, 1.1 as 10% faster.
    public float AttackSpeedMultiplier => AttackSpeed / 100f;

    // 150 means 1.5x critical damage.
    public float CriticalDamageMultiplier => CriticalDamage / 100f;

    public void ApplyStats(float newAttackPower, float newAttackSpeed, float newCriticalChance, float newCriticalDamage)
    {
        attackPower = Mathf.Max(0f, newAttackPower);
        attackSpeed = Mathf.Max(0.01f, newAttackSpeed);
        criticalChance = Mathf.Clamp(newCriticalChance, 0f, 100f);
        criticalDamage = Mathf.Max(0f, newCriticalDamage);
        StatusChanged?.Invoke();
    }
}
