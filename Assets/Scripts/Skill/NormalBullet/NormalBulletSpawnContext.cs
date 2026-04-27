using UnityEngine;

public readonly struct NormalBulletSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public NormalBulletRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public NormalBulletSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        NormalBulletRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        DamageContext = damageContext;
        RuntimeData = runtimeData;
        Position = position;
        Direction = direction;
        OwnerRoot = ownerRoot;
    }
}
