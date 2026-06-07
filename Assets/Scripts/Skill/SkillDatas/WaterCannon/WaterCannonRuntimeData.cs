using UnityEngine;

public readonly struct WaterCannonRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public LayerMask TargetLayers { get; }

    public WaterCannonRuntimeData(float speed, float lifeTime, LayerMask targetLayers)
    {
        Speed = speed;
        LifeTime = lifeTime;
        TargetLayers = targetLayers;
    }
}
