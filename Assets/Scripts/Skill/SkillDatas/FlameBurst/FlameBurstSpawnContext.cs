using UnityEngine;

public readonly struct FlameBurstSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public FlameBurstRuntimeData RuntimeData { get; }
    public Vector3 WorldPosition { get; }
    public Quaternion WorldRotation { get; }
    public Vector3 LocalScale { get; }
    public Transform OwnerRoot { get; }

    public FlameBurstSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        FlameBurstRuntimeData runtimeData,
        Vector3 worldPosition,
        Quaternion worldRotation,
        Vector3 localScale,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        DamageContext = damageContext;
        RuntimeData = runtimeData;
        WorldPosition = worldPosition;
        WorldRotation = worldRotation;
        LocalScale = localScale;
        OwnerRoot = ownerRoot;
    }
}
