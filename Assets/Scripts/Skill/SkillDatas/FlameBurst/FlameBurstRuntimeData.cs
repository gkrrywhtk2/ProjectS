using UnityEngine;

public readonly struct FlameBurstRuntimeData
{
    public float ActiveDuration { get; }
    public float RangeMultiplier { get; }
    public LayerMask TargetLayers { get; }
    public bool CanIncinerate { get; }
    public float IncinerationChancePercent { get; }
    public GameObject[] ImpactEffectPrefabs { get; }

    public FlameBurstRuntimeData(
        float activeDuration,
        float rangeMultiplier,
        LayerMask targetLayers,
        bool canIncinerate,
        float incinerationChancePercent,
        GameObject[] impactEffectPrefabs)
    {
        ActiveDuration = Mathf.Max(0.01f, activeDuration);
        RangeMultiplier = Mathf.Max(0.01f, rangeMultiplier);
        TargetLayers = targetLayers;
        CanIncinerate = canIncinerate;
        IncinerationChancePercent = Mathf.Clamp(incinerationChancePercent, 0f, 100f);
        ImpactEffectPrefabs = impactEffectPrefabs;
    }
}
