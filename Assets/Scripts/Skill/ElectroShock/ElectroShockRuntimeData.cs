using UnityEngine;

public readonly struct ElectroShockRuntimeData
{
    public float ActiveDuration { get; }
    public float DamageInterval { get; }
    public LayerMask TargetLayers { get; }

    public ElectroShockRuntimeData(float activeDuration, float damageInterval, LayerMask targetLayers)
    {
        ActiveDuration = Mathf.Max(0f, activeDuration);
        DamageInterval = Mathf.Max(0.01f, damageInterval);
        TargetLayers = targetLayers;
    }
}
