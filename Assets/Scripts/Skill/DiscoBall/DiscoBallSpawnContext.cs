using UnityEngine;

public readonly struct DiscoBallSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public DiscoBallRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public DiscoBallSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        DiscoBallRuntimeData runtimeData,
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
