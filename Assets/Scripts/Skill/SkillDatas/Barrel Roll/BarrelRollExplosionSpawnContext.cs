using UnityEngine;

public readonly struct BarrelRollExplosionSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public Vector3 Position { get; }
    public float Radius { get; }
    public float LifeTime { get; }
    public LayerMask TargetLayers { get; }
    public Transform OwnerRoot { get; }

    public BarrelRollExplosionSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        Vector3 position,
        float radius,
        float lifeTime,
        LayerMask targetLayers,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        DamageContext = damageContext;
        Position = position;
        Radius = Mathf.Max(0.01f, radius);
        LifeTime = Mathf.Max(0.01f, lifeTime);
        TargetLayers = targetLayers;
        OwnerRoot = ownerRoot;
    }
}
