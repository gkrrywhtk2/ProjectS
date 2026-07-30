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

    public TornadoRuntimeData(
        float moveSpeed,
        float lifeTime,
        float damageTickInterval,
        float pullForce,
        float pullDuration,
        float rangeMultiplier,
        LayerMask targetLayers)
    {
        MoveSpeed = Mathf.Max(0f, moveSpeed);
        LifeTime = Mathf.Max(0.1f, lifeTime);
        DamageTickInterval = Mathf.Max(0.05f, damageTickInterval);
        PullForce = Mathf.Max(0f, pullForce);
        PullDuration = Mathf.Max(0f, pullDuration);
        RangeMultiplier = Mathf.Max(0.1f, rangeMultiplier);
        TargetLayers = targetLayers;
    }
}
