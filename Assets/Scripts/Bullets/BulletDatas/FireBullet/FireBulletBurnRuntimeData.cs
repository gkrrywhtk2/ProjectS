using UnityEngine;

public readonly struct FireBulletBurnRuntimeData
{
    public bool EnableBurnEffect { get; }
    public float BurnDamageCoefficientPercent { get; }
    public float BurnDuration { get; }
    public float BurnTickInterval { get; }

    public FireBulletBurnRuntimeData(
        bool enableBurnEffect,
        float burnDamageCoefficientPercent,
        float burnDuration,
        float burnTickInterval)
    {
        EnableBurnEffect = enableBurnEffect;
        BurnDamageCoefficientPercent = Mathf.Max(0f, burnDamageCoefficientPercent);
        BurnDuration = Mathf.Max(0f, burnDuration);
        BurnTickInterval = Mathf.Max(0.01f, burnTickInterval);
    }

    public int ResolveBurnDamage(float attackerAttackPower)
    {
        float damage = Mathf.Max(0f, attackerAttackPower) * (BurnDamageCoefficientPercent / 100f);
        return Mathf.Max(1, Mathf.RoundToInt(damage));
    }
}
