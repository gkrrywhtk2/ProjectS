using UnityEngine;

[System.Serializable]
public struct NormalBulletRuntimeStats
{
    [SerializeField] float attackPowerBonusPercent;
    [SerializeField] float attackSpeedBonusPercent;
    [SerializeField] float projectileSpeed;
    [SerializeField] float projectileLifeTime;
    [SerializeField] int projectilePenetration;
    [SerializeField] int projectileCount;
    [SerializeField] bool enableShockwave;
    [SerializeField] float shockwaveRadius;
    [SerializeField] int shockwaveDamage;

    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float AttackSpeedBonusPercent => attackSpeedBonusPercent;
    public float AttackPowerMultiplier => 1f + (attackPowerBonusPercent / 100f);
    public float AttackSpeedMultiplier => 1f + (attackSpeedBonusPercent / 100f);
    public float ProjectileSpeed => projectileSpeed;
    public float ProjectileLifeTime => projectileLifeTime;
    public int ProjectilePenetration => Mathf.Max(1, projectilePenetration);
    public int ProjectileCount => Mathf.Max(1, projectileCount);
    public bool EnableShockwave => enableShockwave;
    public float ShockwaveRadius => shockwaveRadius;
    public int ShockwaveDamage => shockwaveDamage;

    public static NormalBulletRuntimeStats CreateFromBulletData(BulletData bulletData)
    {
        return new NormalBulletRuntimeStats
        {
            attackPowerBonusPercent = 0f,
            attackSpeedBonusPercent = 0f,
            projectileSpeed = bulletData != null ? bulletData.Speed : 0f,
            projectileLifeTime = bulletData != null ? bulletData.LifeTime : 0f,
            projectilePenetration = bulletData != null ? Mathf.Max(1, bulletData.Penetration) : 1,
            projectileCount = 1,
            enableShockwave = false,
            shockwaveRadius = 0f,
            shockwaveDamage = 0
        };
    }

    public void ApplyEffect(NormalBulletTraitLevelEffect effect)
    {
        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        attackSpeedBonusPercent += effect.AttackSpeedBonusPercent;
        projectileSpeed += effect.ProjectileSpeedFlat;
        projectileLifeTime += effect.ProjectileLifeTimeFlat;
        projectilePenetration = Mathf.Max(1, projectilePenetration + effect.PenetrationBonus);
        projectileCount = Mathf.Max(1, projectileCount + effect.ProjectileCountBonus);
        enableShockwave |= effect.EnableShockwave;
        shockwaveRadius += effect.ShockwaveRadius;
        shockwaveDamage += effect.ShockwaveDamage;
    }
}
