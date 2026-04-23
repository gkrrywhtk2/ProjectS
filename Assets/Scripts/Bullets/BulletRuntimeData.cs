using UnityEngine;

public readonly struct BulletRuntimeData
{
    public bool HasOverride { get; }
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }

    BulletRuntimeData(bool hasOverride, float speed, float lifeTime, int penetration)
    {
        HasOverride = hasOverride;
        Speed = speed;
        LifeTime = lifeTime;
        Penetration = penetration;
    }

    public static BulletRuntimeData Create(float speed, float lifeTime, int penetration)
    {
        return new BulletRuntimeData(
            true,
            Mathf.Max(0f, speed),
            Mathf.Max(0f, lifeTime),
            Mathf.Max(1, penetration));
    }

    public float ResolveSpeed(BulletData bulletData)
    {
        return HasOverride ? Speed : bulletData != null ? bulletData.Speed : 0f;
    }

    public float ResolveLifeTime(BulletData bulletData)
    {
        return HasOverride ? LifeTime : bulletData != null ? bulletData.LifeTime : 0f;
    }

    public int ResolvePenetration(BulletData bulletData)
    {
        return HasOverride ? Mathf.Max(1, Penetration) : bulletData != null ? Mathf.Max(1, bulletData.Penetration) : 1;
    }
}
