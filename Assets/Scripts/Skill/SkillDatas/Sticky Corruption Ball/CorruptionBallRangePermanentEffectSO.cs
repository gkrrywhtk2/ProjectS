using UnityEngine;

[CreateAssetMenu(
    fileName = "CorruptionBallRangePermanentEffect",
    menuName = "Skill/Permanent Effects/Sticky Corruption Ball/Range Bonus")]
public class CorruptionBallRangePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float rangeBonusPercent = 10f;

    public float RangeBonusPercent => rangeBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is CorruptionBallRuntimeManager corruptionBallRuntimeManager)
        {
            corruptionBallRuntimeManager.AddPermanentRangeBonusPercent(rangeBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[CorruptionBallRangePermanentEffectSO] Runtime manager must be CorruptionBallRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Range)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            currentValue.Value * rangeBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        rangeBonusPercent = Mathf.Max(0f, rangeBonusPercent);
    }
}
