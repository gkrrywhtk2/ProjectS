using UnityEngine;

public readonly struct ShurikenRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float DamageBonusPerPenetrationPercent { get; }
    public LayerMask TargetLayers { get; }

    public ShurikenRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float damageBonusPerPenetrationPercent,
        LayerMask targetLayers)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0f, lifeTime);
        Penetration = Mathf.Max(0, penetration);
        DamageBonusPerPenetrationPercent = Mathf.Max(0f, damageBonusPerPenetrationPercent);
        TargetLayers = targetLayers;
    }
}
