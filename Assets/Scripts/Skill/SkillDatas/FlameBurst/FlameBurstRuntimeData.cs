using UnityEngine;

public readonly struct FlameBurstRuntimeData
{
    public float ActiveDuration { get; }
    public float RangeMultiplier { get; }
    public LayerMask TargetLayers { get; }

    public FlameBurstRuntimeData(float activeDuration, float rangeMultiplier, LayerMask targetLayers)
    {
        ActiveDuration = Mathf.Max(0.01f, activeDuration);
        RangeMultiplier = Mathf.Max(0.01f, rangeMultiplier);
        TargetLayers = targetLayers;
    }
}
