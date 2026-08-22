using UnityEngine;

public readonly struct BarrelRollRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public float ScaleMultiplier { get; }
    public float DamageTickInterval { get; }
    public float MinExplosionDelay { get; }
    public float MaxExplosionDelay { get; }
    public float ExplosionRadius { get; }
    public float ExplosionLifeTime { get; }
    public int ExplosionInitialPoolSize { get; }
    public float KnockbackForce { get; }
    public float KnockbackDuration { get; }
    public bool StickyEnabled { get; }
    public float StickyApplyChance { get; }
    public MonsterStatusEffectRequest StickyRequest { get; }
    public bool ManualDetonationEnabled { get; }
    public LayerMask TargetLayers { get; }

    public BarrelRollRuntimeData(
        float speed,
        float lifeTime,
        float scaleMultiplier,
        float damageTickInterval,
        float minExplosionDelay,
        float maxExplosionDelay,
        float explosionRadius,
        float explosionLifeTime,
        int explosionInitialPoolSize,
        float knockbackForce,
        float knockbackDuration,
        bool stickyEnabled,
        float stickyApplyChance,
        MonsterStatusEffectRequest stickyRequest,
        bool manualDetonationEnabled,
        LayerMask targetLayers)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0.01f, lifeTime);
        ScaleMultiplier = Mathf.Max(0.01f, scaleMultiplier);
        DamageTickInterval = Mathf.Max(0.01f, damageTickInterval);
        MinExplosionDelay = Mathf.Max(0.01f, minExplosionDelay);
        MaxExplosionDelay = Mathf.Max(MinExplosionDelay, maxExplosionDelay);
        ExplosionRadius = Mathf.Max(0.01f, explosionRadius);
        ExplosionLifeTime = Mathf.Max(0.01f, explosionLifeTime);
        ExplosionInitialPoolSize = Mathf.Max(0, explosionInitialPoolSize);
        KnockbackForce = Mathf.Max(0f, knockbackForce);
        KnockbackDuration = Mathf.Max(0f, knockbackDuration);
        StickyEnabled = stickyEnabled;
        StickyApplyChance = Mathf.Clamp01(stickyApplyChance);
        StickyRequest = stickyRequest;
        ManualDetonationEnabled = manualDetonationEnabled;
        TargetLayers = targetLayers;
    }
}
