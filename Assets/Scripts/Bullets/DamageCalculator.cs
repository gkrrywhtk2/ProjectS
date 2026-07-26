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

        bool finalCanCritical = canCritical;
        float criticalChance = finalCanCritical ? heroFinalStatus.CriticalChance : 0f;
        float criticalDamageMultiplier = finalCanCritical
            ? Mathf.Max(0f, heroFinalStatus.CriticalDamageMultiplier + skillCriticalDamageBonusPercent / 100f)
            : 1f;
        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(baseDamage));

        return new DamageContext(
            skillId,
            attackerRoot,
            finalAttackerAttackPower,
            baseDamage,
            finalDamage,
            finalCanCritical,
            false,
            criticalChance,
            criticalDamageMultiplier);
    }

    public static DamageContext ResolveForHit(DamageContext damageContext)
    {
        if (damageContext.IsResolved || damageContext.FinalDamage <= 0)
        {
            return damageContext;
        }

        bool isCritical = damageContext.CanCritical
            && Random.value < (damageContext.CriticalChance / 100f);
        float criticalDamageMultiplier = isCritical
            ? Mathf.Max(0f, damageContext.CriticalDamageMultiplier)
            : 1f;
        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(damageContext.FinalDamage * criticalDamageMultiplier));

        return new DamageContext(
            damageContext.SkillId,
            damageContext.AttackerRoot,
            damageContext.AttackerAttackPower,
            damageContext.BaseDamage,
            finalDamage,
            damageContext.CanCritical,
            isCritical,
            damageContext.CriticalChance,
            damageContext.CriticalDamageMultiplier,
            true);
    }
}
