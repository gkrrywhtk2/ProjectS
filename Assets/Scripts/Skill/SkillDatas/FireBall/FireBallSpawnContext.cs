using UnityEngine;

public readonly struct FireBallSpawnContext
{
    public GameObject SourcePrefab { get; }
    public GameObject ExplosionPrefab { get; }
    public DamageContext DirectDamageContext { get; }
    public DamageContext ExplosionDamageContext { get; }
    public FireBallRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public FireBallSpawnContext(
        GameObject sourcePrefab,
        GameObject explosionPrefab,
        DamageContext directDamageContext,
        DamageContext explosionDamageContext,
        FireBallRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        ExplosionPrefab = explosionPrefab;
        DirectDamageContext = directDamageContext;
        ExplosionDamageContext = explosionDamageContext;
        RuntimeData = runtimeData;
        Position = position;
        Direction = direction;
        OwnerRoot = ownerRoot;
    }
}
