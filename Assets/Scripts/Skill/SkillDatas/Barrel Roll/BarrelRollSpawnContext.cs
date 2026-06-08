using UnityEngine;

public readonly struct BarrelRollSpawnContext
{
    public GameObject SourcePrefab { get; }
    public GameObject ExplosionPrefab { get; }
    public DamageContext ContactDamageContext { get; }
    public DamageContext ExplosionDamageContext { get; }
    public BarrelRollRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public BarrelRollSpawnContext(
        GameObject sourcePrefab,
        GameObject explosionPrefab,
        DamageContext contactDamageContext,
        DamageContext explosionDamageContext,
        BarrelRollRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        ExplosionPrefab = explosionPrefab;
        ContactDamageContext = contactDamageContext;
        ExplosionDamageContext = explosionDamageContext;
        RuntimeData = runtimeData;
        Position = position;
        Direction = direction;
        OwnerRoot = ownerRoot;
    }
}
