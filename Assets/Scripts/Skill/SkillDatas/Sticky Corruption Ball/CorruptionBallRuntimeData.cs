using UnityEngine;

public readonly struct CorruptionBallRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public float ScaleMultiplier { get; }
    public float DamageTickInterval { get; }
    public float InitialKnockbackForce { get; }
    public float InitialKnockbackDuration { get; }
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
        float initialKnockbackForce,
        float initialKnockbackDuration,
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
        InitialKnockbackForce = Mathf.Max(0f, initialKnockbackForce);
        InitialKnockbackDuration = Mathf.Max(0f, initialKnockbackDuration);
        SlowSpeedMultiplier = slowSpeedMultiplier;
        SlowDuration = slowDuration;
        PoisonEnabled = poisonEnabled;
        PoisonDuration = poisonDuration;
        PoisonTickInterval = poisonTickInterval;
        TargetLayers = targetLayers;
    }
}
