using UnityEngine;

public readonly struct FireBallRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float ExplosionRadius { get; }
    public float ExplosionLifeTime { get; }
    public int ExplosionInitialPoolSize { get; }
    public LayerMask TargetLayers { get; }

    public FireBallRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float explosionRadius,
        float explosionLifeTime,
        int explosionInitialPoolSize,
        LayerMask targetLayers)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0f, lifeTime);
        Penetration = Mathf.Max(0, penetration);
        ExplosionRadius = Mathf.Max(0.01f, explosionRadius);
        ExplosionLifeTime = Mathf.Max(0.01f, explosionLifeTime);
        ExplosionInitialPoolSize = Mathf.Max(0, explosionInitialPoolSize);
        TargetLayers = targetLayers;
    }
}
