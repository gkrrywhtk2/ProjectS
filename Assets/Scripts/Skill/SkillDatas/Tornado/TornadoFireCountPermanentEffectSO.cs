using UnityEngine;

[CreateAssetMenu(
    fileName = "TornadoFireCountPermanentEffect",
    menuName = "Skill/Tornado/Permanent Effects/Fire Count Bonus")]
public class TornadoFireCountPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0)] private int fireCountBonus = 1;

    public int FireCountBonus => fireCountBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is TornadoRuntimeManager tornadoRuntimeManager)
        {
            tornadoRuntimeManager.AddPermanentFireCountBonus(fireCountBonus);
            return;
        }

        Debug.LogWarning(
            $"[TornadoFireCountPermanentEffectSO] Runtime manager cannot receive tornado fire count: {runtimeManager?.GetType().Name}");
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

        deltaValue = new SkillStatValueData(SkillStatValueFormat.Count, fireCountBonus);
        return true;
    }

    void OnValidate()
    {
        fireCountBonus = Mathf.Max(0, fireCountBonus);
    }
}
