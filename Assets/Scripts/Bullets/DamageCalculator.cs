using UnityEngine;

public static class DamageCalculator
{
    public static DamageContext Build(
        HeroFinalStatus heroFinalStatus,
        BulletData bulletData,
        Transform attackerRoot,
        float attackPowerMultiplier = 1f)
    {
        if (heroFinalStatus == null || bulletData == null)
        {
            return default;
        }

        float clampedAttackPowerMultiplier = Mathf.Max(0f, attackPowerMultiplier);
        float baseDamage = heroFinalStatus.AttackPower * (bulletData.AttackCoefficient / 100f) * clampedAttackPowerMultiplier;

        bool canCritical = bulletData.CanCritical;
        float criticalChance = canCritical ? heroFinalStatus.CriticalChance : 0f;
        bool isCritical = canCritical && Random.value < (criticalChance / 100f);
        float criticalDamageMultiplier = isCritical ? heroFinalStatus.CriticalDamageMultiplier : 1f;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * criticalDamageMultiplier));

        return new DamageContext(
            bulletData,
            attackerRoot,
            heroFinalStatus.AttackPower * clampedAttackPowerMultiplier,
            baseDamage,
            finalDamage,
            canCritical,
            isCritical,
            criticalChance,
            criticalDamageMultiplier);
    }

    public static DamageContext Build(
        HeroFinalStatus heroFinalStatus,
        Transform attackerRoot,
        float attackCoefficient,
        bool canCritical,
        float attackPowerMultiplier = 1f)
    {
        if (heroFinalStatus == null)
        {
            return default;
        }

        float clampedAttackPowerMultiplier = Mathf.Max(0f, attackPowerMultiplier);
        float finalAttackerAttackPower = heroFinalStatus.AttackPower * clampedAttackPowerMultiplier;
        float baseDamage = finalAttackerAttackPower * (Mathf.Max(0f, attackCoefficient) / 100f);

        float criticalChance = canCritical ? heroFinalStatus.CriticalChance : 0f;
        bool isCritical = canCritical && Random.value < (criticalChance / 100f);
        float criticalDamageMultiplier = isCritical ? heroFinalStatus.CriticalDamageMultiplier : 1f;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * criticalDamageMultiplier));

        return new DamageContext(
            null,
            attackerRoot,
            finalAttackerAttackPower,
            baseDamage,
            finalDamage,
            canCritical,
            isCritical,
            criticalChance,
            criticalDamageMultiplier);
    }
}
