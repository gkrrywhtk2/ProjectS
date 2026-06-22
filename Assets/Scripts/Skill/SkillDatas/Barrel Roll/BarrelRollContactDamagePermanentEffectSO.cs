using UnityEngine;

[CreateAssetMenu(
    fileName = "BarrelRollContactDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/Barrel Roll/Contact Damage Bonus")]
public class BarrelRollContactDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float damageBonusPercent = 10f;

    public float DamageBonusPercent => damageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BarrelRollRuntimeManager barrelRollRuntimeManager)
        {
            barrelRollRuntimeManager.AddPermanentContactDamageBonusPercent(damageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[BarrelRollContactDamagePermanentEffectSO] Runtime manager must be BarrelRollRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.AttackPower)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            currentValue.Value * damageBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        damageBonusPercent = Mathf.Max(0f, damageBonusPercent);
    }
}
