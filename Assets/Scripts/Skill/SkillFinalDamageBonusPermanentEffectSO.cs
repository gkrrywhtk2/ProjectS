using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillFinalDamageBonusPermanentEffect",
    menuName = "Skill/Permanent Effects/Final Damage Bonus")]
public class SkillFinalDamageBonusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField] private float finalDamageBonusPercent = 10f;

    public float FinalDamageBonusPercent => finalDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is ISkillPermanentEffectReceiver receiver)
        {
            receiver.AddPermanentFinalDamageBonusPercent(finalDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[SkillFinalDamageBonusPermanentEffectSO] Runtime manager cannot receive permanent effects: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.AttackPower && statType != SkillStatType.ExplosionDamage)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            currentValue.Value * finalDamageBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }
}
