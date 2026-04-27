using UnityEngine;

public readonly struct NormalBulletRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public LayerMask TargetLayers { get; }

    public NormalBulletRuntimeData(float speed, float lifeTime, int penetration, LayerMask targetLayers)
    {
        Speed = Mathf.Max(0f, speed);
        LifeTime = Mathf.Max(0f, lifeTime);
        Penetration = Mathf.Max(1, penetration);
        TargetLayers = targetLayers;
    }
}
