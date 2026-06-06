using UnityEngine;

public readonly struct CorruptionBallRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public float ScaleMultiplier { get; }
    public float DamageTickInterval { get; }
    public float SlowSpeedMultiplier { get; }
    public float SlowDuration { get; }
    public bool PoisonEnabled { get; }
    public float PoisonDuration { get; }
    public float PoisonTickInterval { get; }
    public LayerMask TargetLayers { get; }

    public CorruptionBallRuntimeData(
        float speed,
        float lifeTime,
        float scaleMultiplier,
        float damageTickInterval,
        float slowSpeedMultiplier,
        float slowDuration,
        bool poisonEnabled,
        float poisonDuration,
        float poisonTickInterval,
        LayerMask targetLayers)
    {
        Speed = speed;
        LifeTime = lifeTime;
        ScaleMultiplier = scaleMultiplier;
        DamageTickInterval = damageTickInterval;
        SlowSpeedMultiplier = slowSpeedMultiplier;
        SlowDuration = slowDuration;
        PoisonEnabled = poisonEnabled;
        PoisonDuration = poisonDuration;
        PoisonTickInterval = poisonTickInterval;
        TargetLayers = targetLayers;
    }
}
