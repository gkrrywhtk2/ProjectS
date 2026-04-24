using UnityEngine;

[System.Serializable]
public struct FireBulletRuntimeStats
{
    [SerializeField] float attackPowerBonusPercent;
    [SerializeField] float cooldownReductionPercent;
    [SerializeField] float projectileSpeed;
    [SerializeField] float projectileLifeTime;
    [SerializeField] int projectilePenetration;
    [SerializeField] bool enableBurnEffect;
    [SerializeField] float burnDamageCoefficientPercent;
    [SerializeField] float burnDuration;
    [SerializeField] float burnTickInterval;
    [SerializeField] bool enableShockWave;
    [SerializeField] float shockWaveRadius;
    [SerializeField] float shockWaveDamageCoefficientPercent;

    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public float AttackPowerMultiplier => 1f + (attackPowerBonusPercent / 100f);
    public float CooldownMultiplier => 1f / Mathf.Max(0.01f, 1f + (cooldownReductionPercent / 100f));
    public float ProjectileSpeed => projectileSpeed;
    public float ProjectileLifeTime => projectileLifeTime;
    public int ProjectilePenetration => Mathf.Max(1, projectilePenetration);
    public bool EnableBurnEffect => enableBurnEffect;
    public float BurnDamageCoefficientPercent => burnDamageCoefficientPercent;
    public float BurnDuration => burnDuration;
    public float BurnTickInterval => burnTickInterval;
    public bool EnableShockWave => enableShockWave;
    public float ShockWaveRadius => shockWaveRadius;
    public float ShockWaveDamageCoefficientPercent => shockWaveDamageCoefficientPercent;

    public static FireBulletRuntimeStats CreateFromBulletData(
        BulletData bulletData,
        float baseBurnDamageCoefficientPercent,
        float baseBurnDuration,
        float baseBurnTickInterval)
    {
        return new FireBulletRuntimeStats
        {
            attackPowerBonusPercent = 0f,
            cooldownReductionPercent = 0f,
            projectileSpeed = bulletData != null ? bulletData.Speed : 0f,
            projectileLifeTime = bulletData != null ? bulletData.LifeTime : 0f,
            projectilePenetration = bulletData != null ? Mathf.Max(1, bulletData.Penetration) : 1,
            enableBurnEffect = false,
            burnDamageCoefficientPercent = Mathf.Max(0f, baseBurnDamageCoefficientPercent),
            burnDuration = Mathf.Max(0f, baseBurnDuration),
            burnTickInterval = Mathf.Max(0.01f, baseBurnTickInterval),
            enableShockWave = false,
            shockWaveRadius = 0f,
            shockWaveDamageCoefficientPercent = 0f
        };
    }

    public void ApplyEffect(FireBulletTraitLevelEffect effect)
    {
        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        cooldownReductionPercent += effect.CooldownReductionPercent;
        projectileSpeed += effect.ProjectileSpeedFlat;
        projectileLifeTime += effect.ProjectileLifeTimeFlat;
        projectilePenetration = Mathf.Max(1, projectilePenetration + effect.PenetrationBonus);
        enableBurnEffect |= effect.EnableBurnEffect;
        burnDamageCoefficientPercent = Mathf.Max(0f, burnDamageCoefficientPercent + effect.BurnDamageBonusPercent);
        burnDuration += effect.BurnDurationFlat;
        burnTickInterval = Mathf.Max(0.01f, burnTickInterval + effect.BurnTickIntervalFlat);
        enableShockWave |= effect.EnableShockWave;
        shockWaveRadius = Mathf.Max(0f, shockWaveRadius + effect.ShockWaveRadius);
        shockWaveDamageCoefficientPercent = Mathf.Max(0f, shockWaveDamageCoefficientPercent + effect.ShockWaveDamageCoefficientPercent);
    }
}
