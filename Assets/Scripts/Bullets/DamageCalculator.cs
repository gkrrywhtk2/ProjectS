using UnityEngine;

public static class DamageCalculator
{
    public static DamageContext Build(
        int skillId,
        HeroFinalStatus heroFinalStatus,
        Transform attackerRoot,
        float attackCoefficient,
        bool canCritical,
        float attackPowerMultiplier = 1f,
        float skillCriticalDamageBonusPercent = 0f)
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
        float criticalDamageMultiplier = isCritical
            ? Mathf.Max(0f, heroFinalStatus.CriticalDamageMultiplier + skillCriticalDamageBonusPercent / 100f)
            : 1f;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(baseDamage * criticalDamageMultiplier));

        return new DamageContext(
            skillId,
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
