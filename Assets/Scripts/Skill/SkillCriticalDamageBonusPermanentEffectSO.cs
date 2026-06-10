using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillCriticalDamageBonusPermanentEffect",
    menuName = "Skill/Permanent Effects/Critical Damage Bonus")]
public class SkillCriticalDamageBonusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float criticalDamageBonusPercent = 10f;

    public float CriticalDamageBonusPercent => criticalDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is ISkillPermanentEffectReceiver receiver)
        {
            receiver.AddPermanentCriticalDamageBonusPercent(criticalDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[SkillCriticalDamageBonusPermanentEffectSO] Runtime manager cannot receive permanent effects: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.CriticalDamage)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            SkillStatValueFormat.Percent,
            criticalDamageBonusPercent,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        criticalDamageBonusPercent = Mathf.Max(0f, criticalDamageBonusPercent);
    }
}
