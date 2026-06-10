using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillPenetrationBonusPermanentEffect",
    menuName = "Skill/Permanent Effects/Penetration Bonus")]
public class SkillPenetrationBonusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0)] private int penetrationBonus = 1;

    public int PenetrationBonus => penetrationBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is ISkillPermanentEffectReceiver receiver)
        {
            receiver.AddPermanentPenetrationBonus(penetrationBonus);
            return;
        }

        Debug.LogWarning(
            $"[SkillPenetrationBonusPermanentEffectSO] Runtime manager cannot receive permanent effects: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Penetration)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            SkillStatValueFormat.Count,
            penetrationBonus);
        return true;
    }

    void OnValidate()
    {
        penetrationBonus = Mathf.Max(0, penetrationBonus);
    }
}
