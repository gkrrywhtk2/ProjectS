using UnityEngine;

public readonly struct BallLightningRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float ParalysisChance { get; }
    public float ParalysisDuration { get; }
    public LayerMask TargetLayers { get; }
    public bool PlazmaBallEnabled { get; }
    public GameObject PlazmaBallPrefab { get; }
    public DamageContext PlazmaBallDamageContext { get; }
    public float PlazmaBallLifeTime { get; }
    public float PlazmaBallTickInterval { get; }
    public float PlazmaBallSlowPercent { get; }
    public float PlazmaBallSlowRefreshDuration { get; }

    public BallLightningRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float paralysisChance,
        float paralysisDuration,
        LayerMask targetLayers,
        bool plazmaBallEnabled,
        GameObject plazmaBallPrefab,
        DamageContext plazmaBallDamageContext,
        float plazmaBallLifeTime,
        float plazmaBallTickInterval,
        float plazmaBallSlowPercent,
        float plazmaBallSlowRefreshDuration)
    {
        Speed = speed;
        LifeTime = lifeTime;
        Penetration = penetration;
        ParalysisChance = paralysisChance;
        ParalysisDuration = paralysisDuration;
        TargetLayers = targetLayers;
        PlazmaBallEnabled = plazmaBallEnabled;
        PlazmaBallPrefab = plazmaBallPrefab;
        PlazmaBallDamageContext = plazmaBallDamageContext;
        PlazmaBallLifeTime = Mathf.Max(0f, plazmaBallLifeTime);
        PlazmaBallTickInterval = Mathf.Max(0.01f, plazmaBallTickInterval);
        PlazmaBallSlowPercent = Mathf.Clamp(plazmaBallSlowPercent, 0f, 100f);
        PlazmaBallSlowRefreshDuration = Mathf.Max(0.01f, plazmaBallSlowRefreshDuration);
    }
}
