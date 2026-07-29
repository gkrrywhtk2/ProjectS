using UnityEngine;

public readonly struct FireBallRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float ExplosionRadius { get; }
    public float ExplosionForwardOffset { get; }
    public float ExplosionLifeTime { get; }
    public int ExplosionInitialPoolSize { get; }
    public LayerMask TargetLayers { get; }
    public DamageContext BurnDamageContext { get; }
    public float BurnChance { get; }
    public float BurnTickInterval { get; }
    public bool CanApplyBurn => BurnChance > 0f && BurnDamageContext.FinalDamage > 0;

    public FireBallRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float explosionRadius,
        float explosionForwardOffset,
        float explosionLifeTime,
        int explosionInitialPoolSize,
        LayerMask targetLayers,
        DamageContext burnDamageContext,
        float burnChance,
        float burnTickInterval)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0f, lifeTime);
        Penetration = Mathf.Max(0, penetration);
        ExplosionRadius = Mathf.Max(0.01f, explosionRadius);
        ExplosionForwardOffset = Mathf.Max(0f, explosionForwardOffset);
        ExplosionLifeTime = Mathf.Max(0.01f, explosionLifeTime);
        ExplosionInitialPoolSize = Mathf.Max(0, explosionInitialPoolSize);
        TargetLayers = targetLayers;
        BurnDamageContext = burnDamageContext;
        BurnChance = Mathf.Clamp01(burnChance);
        BurnTickInterval = Mathf.Max(0.01f, burnTickInterval);
    }
}
