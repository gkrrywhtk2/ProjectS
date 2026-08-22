using UnityEngine;

public readonly struct FireBallExplosionSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public Vector3 Position { get; }
    public float Radius { get; }
    public float LifeTime { get; }
    public LayerMask TargetLayers { get; }
    public Transform OwnerRoot { get; }
    public MonsterStatusEffectRequest BurnRequest { get; }
    public float BurnChance { get; }
    public bool CanApplyBurn => BurnChance > 0f &&
        BurnRequest.UsesDamageContext &&
        BurnRequest.DamageContext.FinalDamage > 0;

    public FireBallExplosionSpawnContext(
        GameObject sourcePrefab,
        DamageContext damageContext,
        Vector3 position,
        float radius,
        float lifeTime,
        LayerMask targetLayers,
        Transform ownerRoot,
        MonsterStatusEffectRequest burnRequest,
        float burnChance)
    {
        SourcePrefab = sourcePrefab;
        DamageContext = damageContext;
        Position = position;
        Radius = Mathf.Max(0.01f, radius);
        LifeTime = Mathf.Max(0.01f, lifeTime);
        TargetLayers = targetLayers;
        OwnerRoot = ownerRoot;
        BurnRequest = burnRequest;
        BurnChance = Mathf.Clamp01(burnChance);
    }
}
