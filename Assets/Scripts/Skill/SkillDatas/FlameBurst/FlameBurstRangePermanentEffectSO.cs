using UnityEngine;

[CreateAssetMenu(
    fileName = "FlameBurstRangePermanentEffect",
    menuName = "Skill/Permanent Effects/FlameBurst/Range Bonus")]
public class FlameBurstRangePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float rangeBonusPercent = 10f;

    public float RangeBonusPercent => rangeBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is FlameBurstRuntimeManager flameBurstRuntimeManager)
        {
            flameBurstRuntimeManager.AddPermanentRangeBonusPercent(rangeBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[FlameBurstRangePermanentEffectSO] Runtime manager must be FlameBurstRuntimeManager: {runtimeManager?.GetType().Name}");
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
