using UnityEngine;

public readonly struct CorruptionBallSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public DamageContext PoisonDamageContext { get; }
    public CorruptionBallRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }

    public CorruptionBallSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        DamageContext poisonDamageContext,
        CorruptionBallRuntimeData runtimeData,
        Vector3 position,
        Vector2 direction,
        Transform ownerRoot)
    {
        SourcePrefab = sourcePrefab;
        DamageContext = damageContext;
        PoisonDamageContext = poisonDamageContext;
        RuntimeData = runtimeData;
        Position = position;
        Direction = direction;
        OwnerRoot = ownerRoot;
    }
}
