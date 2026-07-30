using UnityEngine;

[CreateAssetMenu(
    fileName = "TornadoRangePermanentEffect",
    menuName = "Skill/Tornado/Permanent Effects/Range Bonus")]
public class TornadoRangePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float rangeBonusPercent = 10f;

    public float RangeBonusPercent => rangeBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is TornadoRuntimeManager tornadoRuntimeManager)
        {
            tornadoRuntimeManager.AddPermanentRangeBonusPercent(rangeBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[TornadoRangePermanentEffectSO] Runtime manager cannot receive tornado range: {runtimeManager?.GetType().Name}");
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
