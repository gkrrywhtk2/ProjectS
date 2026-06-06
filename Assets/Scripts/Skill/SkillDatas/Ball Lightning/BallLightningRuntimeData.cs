using UnityEngine;

public readonly struct BallLightningRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float ParalysisChance { get; }
    public float ParalysisDuration { get; }
    public LayerMask TargetLayers { get; }

    public BallLightningRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float paralysisChance,
        float paralysisDuration,
        LayerMask targetLayers)
    {
        Speed = speed;
        LifeTime = lifeTime;
        Penetration = penetration;
        ParalysisChance = paralysisChance;
        ParalysisDuration = paralysisDuration;
        TargetLayers = targetLayers;
    }
}
