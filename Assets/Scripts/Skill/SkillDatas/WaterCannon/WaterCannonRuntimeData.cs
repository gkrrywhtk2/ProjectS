using UnityEngine;

public readonly struct WaterCannonRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public LayerMask TargetLayers { get; }
    public int Penetration { get; }

    public WaterCannonRuntimeData(float speed, float lifeTime, LayerMask targetLayers, int penetration = 0)
    {
        Speed = speed;
        LifeTime = lifeTime;
        TargetLayers = targetLayers;
        Penetration = Mathf.Max(0, penetration);
    }
}
