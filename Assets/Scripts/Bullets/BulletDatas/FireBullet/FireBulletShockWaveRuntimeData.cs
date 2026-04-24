using UnityEngine;

public readonly struct FireBulletShockWaveRuntimeData
{
    public bool EnableShockWave { get; }
    public float Radius { get; }
    public float DamageCoefficientPercent { get; }

    public FireBulletShockWaveRuntimeData(
        bool enableShockWave,
        float radius,
        float damageCoefficientPercent)
    {
        EnableShockWave = enableShockWave;
        Radius = Mathf.Max(0f, radius);
        DamageCoefficientPercent = Mathf.Max(0f, damageCoefficientPercent);
    }

    public int ResolveDamage(float attackerAttackPower)
    {
        float damage = Mathf.Max(0f, attackerAttackPower) * (DamageCoefficientPercent / 100f);
        return Mathf.Max(1, Mathf.RoundToInt(damage));
    }
}
