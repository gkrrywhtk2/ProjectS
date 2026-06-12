using UnityEngine;

[CreateAssetMenu(
    fileName = "DiscoBallDurationPermanentEffect",
    menuName = "Skill/Permanent Effects/DiscoBall/Duration Bonus")]
public class DiscoBallDurationPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float durationBonus = 1f;

    public float DurationBonus => durationBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is DiscoBallRuntimeManager discoBallRuntimeManager)
        {
            discoBallRuntimeManager.AddPermanentLifeTimeBonus(durationBonus);
            return;
        }

        Debug.LogWarning(
            $"[DiscoBallDurationPermanentEffectSO] Runtime manager must be DiscoBallRuntimeManager: {runtimeManager?.GetType().Name}");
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

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            durationBonus,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        durationBonus = Mathf.Max(0f, durationBonus);
    }
}
