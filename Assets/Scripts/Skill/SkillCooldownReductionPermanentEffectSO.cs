using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillCooldownReductionPermanentEffect",
    menuName = "Skill/Permanent Effects/Cooldown Reduction")]
public class SkillCooldownReductionPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float cooldownReductionPercent = 5f;

    public float CooldownReductionPercent => cooldownReductionPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is ISkillPermanentEffectReceiver receiver)
        {
            receiver.AddPermanentCooldownReductionPercent(cooldownReductionPercent);
            return;
        }

        Debug.LogWarning(
            $"[SkillCooldownReductionPermanentEffectSO] Runtime manager cannot receive permanent effects: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Cooldown)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            -(currentValue.Value * cooldownReductionPercent / 100f),
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        cooldownReductionPercent = Mathf.Max(0f, cooldownReductionPercent);
    }
}
