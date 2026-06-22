using UnityEngine;

[CreateAssetMenu(
    fileName = "FlameBurstFireCountPermanentEffect",
    menuName = "Skill/Permanent Effects/FlameBurst/Fire Count Bonus")]
public class FlameBurstFireCountPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0)] private int fireCountBonus = 1;

    public int FireCountBonus => fireCountBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is FlameBurstRuntimeManager flameBurstRuntimeManager)
        {
            flameBurstRuntimeManager.AddPermanentAttackCountBonus(fireCountBonus);
            return;
        }

        Debug.LogWarning(
            $"[FlameBurstFireCountPermanentEffectSO] Runtime manager must be FlameBurstRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.FireCount)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            fireCountBonus,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        fireCountBonus = Mathf.Max(0, fireCountBonus);
    }
}
