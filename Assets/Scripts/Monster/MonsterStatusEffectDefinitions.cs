using UnityEngine;

public static class MonsterStatusEffectDefinitions
{
    public const float BurnDuration = 10f;
    public const float BurnAttackCoefficient = 100f;
    public const float BurnTickInterval = 1f;

    public static MonsterStatusEffectRequest CreateBurnRequest(
        int skillId,
        HeroFinalStatus heroFinalStatus,
        Transform attackerRoot)
    {
        DamageContext burnDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            attackerRoot,
            BurnAttackCoefficient,
            false);

        return MonsterStatusEffectRequest.DamageContextTick(
            MonsterStatusEffectType.Burn,
            burnDamageContext,
            BurnDuration,
            BurnTickInterval);
    }
}
