using UnityEngine;

[CreateAssetMenu(
    fileName = "TornadoDurationPermanentEffect",
    menuName = "Skill/Tornado/Permanent Effects/Duration Bonus")]
public class TornadoDurationPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float durationBonus = 1f;

    public float DurationBonus => durationBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is TornadoRuntimeManager tornadoRuntimeManager)
        {
            tornadoRuntimeManager.AddPermanentLifeTimeBonus(durationBonus);
            return;
        }

        Debug.LogWarning(
            $"[TornadoDurationPermanentEffectSO] Runtime manager cannot receive tornado duration: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Duration)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(SkillStatValueFormat.Seconds, durationBonus, currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        durationBonus = Mathf.Max(0f, durationBonus);
    }
}
