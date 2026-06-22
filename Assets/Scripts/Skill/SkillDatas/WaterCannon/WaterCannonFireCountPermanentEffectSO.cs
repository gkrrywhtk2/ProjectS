using UnityEngine;

[CreateAssetMenu(
    fileName = "WaterCannonFireCountPermanentEffect",
    menuName = "Skill/Permanent Effects/WaterCannon/Fire Count Bonus")]
public class WaterCannonFireCountPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0)] private int fireCountBonus = 1;

    public int FireCountBonus => fireCountBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is WaterCannonRuntimeManager waterCannonRuntimeManager)
        {
            waterCannonRuntimeManager.AddPermanentFireCountBonus(fireCountBonus);
            return;
        }

        Debug.LogWarning(
            $"[WaterCannonFireCountPermanentEffectSO] Runtime manager must be WaterCannonRuntimeManager: {runtimeManager?.GetType().Name}");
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
