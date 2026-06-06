using UnityEngine;

public readonly struct BallLightningSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public BallLightningRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public BallLightningSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        BallLightningRuntimeData runtimeData,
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
