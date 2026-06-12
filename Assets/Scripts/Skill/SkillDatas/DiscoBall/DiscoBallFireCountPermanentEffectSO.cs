using UnityEngine;

[CreateAssetMenu(
    fileName = "DiscoBallFireCountPermanentEffect",
    menuName = "Skill/Permanent Effects/DiscoBall/Fire Count Bonus")]
public class DiscoBallFireCountPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0)] private int fireCountBonus = 1;

    public int FireCountBonus => fireCountBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is DiscoBallRuntimeManager discoBallRuntimeManager)
        {
            discoBallRuntimeManager.AddPermanentFireCountBonus(fireCountBonus);
            return;
        }

        Debug.LogWarning(
            $"[DiscoBallFireCountPermanentEffectSO] Runtime manager must be DiscoBallRuntimeManager: {runtimeManager?.GetType().Name}");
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
