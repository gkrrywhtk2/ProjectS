using UnityEngine;

public readonly struct DiscoBallRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public LayerMask TargetLayers { get; }
    public float DamageBonusPerBouncePercent { get; }

    public DiscoBallRuntimeData(
        float speed,
        float lifeTime,
        LayerMask targetLayers,
        float damageBonusPerBouncePercent)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0f, lifeTime);
        TargetLayers = targetLayers;
        DamageBonusPerBouncePercent = Mathf.Max(0f, damageBonusPerBouncePercent);
    }
}
