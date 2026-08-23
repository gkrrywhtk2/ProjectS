using UnityEngine;

public readonly struct BallLightningRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public float ParalysisChance { get; }
    public MonsterStatusEffectRequest ParalysisRequest { get; }
    public LayerMask TargetLayers { get; }
    public bool PlazmaBallEnabled { get; }
    public GameObject PlazmaBallPrefab { get; }
    public DamageContext PlazmaBallDamageContext { get; }
    public float PlazmaBallLifeTime { get; }
    public float PlazmaBallTickInterval { get; }
    public float PlazmaSlowRequestInterval { get; }
    public MonsterStatusEffectRequest PlazmaSlowRequest { get; }

    public BallLightningRuntimeData(
        float speed,
        float lifeTime,
        int penetration,
        float paralysisChance,
        MonsterStatusEffectRequest paralysisRequest,
        LayerMask targetLayers,
        bool plazmaBallEnabled,
        GameObject plazmaBallPrefab,
        DamageContext plazmaBallDamageContext,
        float plazmaBallLifeTime,
        float plazmaBallTickInterval,
        float plazmaSlowRequestInterval,
        MonsterStatusEffectRequest plazmaSlowRequest)
    {
        Speed = speed;
        LifeTime = lifeTime;
        Penetration = penetration;
        ParalysisChance = paralysisChance;
        ParalysisRequest = paralysisRequest;
        TargetLayers = targetLayers;
        PlazmaBallEnabled = plazmaBallEnabled;
        PlazmaBallPrefab = plazmaBallPrefab;
        PlazmaBallDamageContext = plazmaBallDamageContext;
        PlazmaBallLifeTime = Mathf.Max(0f, plazmaBallLifeTime);
        PlazmaBallTickInterval = Mathf.Max(0.01f, plazmaBallTickInterval);
        PlazmaSlowRequestInterval = Mathf.Max(0.01f, plazmaSlowRequestInterval);
        PlazmaSlowRequest = plazmaSlowRequest;
    }
}
