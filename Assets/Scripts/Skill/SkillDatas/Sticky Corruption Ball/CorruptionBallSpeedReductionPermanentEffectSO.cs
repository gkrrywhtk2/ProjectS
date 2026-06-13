using UnityEngine;

[CreateAssetMenu(
    fileName = "CorruptionBallSpeedReductionPermanentEffect",
    menuName = "Skill/Permanent Effects/Sticky Corruption Ball/Speed Reduction")]
public class CorruptionBallSpeedReductionPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float speedReductionPercent = 5f;

    public float SpeedReductionPercent => speedReductionPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is CorruptionBallRuntimeManager corruptionBallRuntimeManager)
        {
            corruptionBallRuntimeManager.AddPermanentSpeedReductionPercent(speedReductionPercent);
            return;
        }

        Debug.LogWarning(
            $"[CorruptionBallSpeedReductionPermanentEffectSO] Runtime manager must be CorruptionBallRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.ProjectileSpeed)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            -(currentValue.Value * speedReductionPercent / 100f),
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        speedReductionPercent = Mathf.Max(0f, speedReductionPercent);
    }
}
