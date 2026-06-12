using UnityEngine;

[CreateAssetMenu(
    fileName = "DiscoBallAttackPowerPermanentEffect",
    menuName = "Skill/Permanent Effects/DiscoBall/Attack Power Bonus")]
public class DiscoBallAttackPowerPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float attackPowerBonusPercent = 10f;

    public float AttackPowerBonusPercent => attackPowerBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is DiscoBallRuntimeManager discoBallRuntimeManager)
        {
            discoBallRuntimeManager.AddPermanentFinalDamageBonusPercent(attackPowerBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[DiscoBallAttackPowerPermanentEffectSO] Runtime manager must be DiscoBallRuntimeManager: {runtimeManager?.GetType().Name}");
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
            currentValue.Value * attackPowerBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        attackPowerBonusPercent = Mathf.Max(0f, attackPowerBonusPercent);
    }
}
