using UnityEngine;

public readonly struct TornadoRuntimeData
{
    public float MoveSpeed { get; }
    public float LifeTime { get; }
    public float DamageTickInterval { get; }
    public float PullForce { get; }
    public float PullDuration { get; }
    public float RangeMultiplier { get; }
    public LayerMask TargetLayers { get; }
    public bool IsFireTornado { get; }
    public MonsterStatusEffectRequest BurnRequest { get; }
    public bool CanApplyBurn => BurnRequest.UsesDamageContext &&
        BurnRequest.DamageContext.FinalDamage > 0;

    public TornadoRuntimeData(
        float moveSpeed,
        float lifeTime,
        float damageTickInterval,
        float pullForce,
        float pullDuration,
        float rangeMultiplier,
        LayerMask targetLayers,
        bool isFireTornado,
        MonsterStatusEffectRequest burnRequest)
    {
        MoveSpeed = Mathf.Max(0f, moveSpeed);
        LifeTime = Mathf.Max(0.1f, lifeTime);
        DamageTickInterval = Mathf.Max(0.05f, damageTickInterval);
        PullForce = Mathf.Max(0f, pullForce);
        PullDuration = Mathf.Max(0f, pullDuration);
        RangeMultiplier = Mathf.Max(0.1f, rangeMultiplier);
        TargetLayers = targetLayers;
        IsFireTornado = isFireTornado;
        BurnRequest = burnRequest;
    }
}
