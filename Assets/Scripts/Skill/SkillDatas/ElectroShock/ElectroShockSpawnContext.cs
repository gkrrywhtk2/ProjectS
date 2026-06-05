using UnityEngine;

public readonly struct ElectroShockSpawnContext
{
    public DamageContext DamageContext { get; }
    public ElectroShockRuntimeData RuntimeData { get; }
    public Transform OwnerRoot { get; }

    public ElectroShockSpawnContext(
        DamageContext damageContext,
        ElectroShockRuntimeData runtimeData,
        Transform ownerRoot)
    {
        DamageContext = damageContext;
        RuntimeData = runtimeData;
        OwnerRoot = ownerRoot;
    }
}
