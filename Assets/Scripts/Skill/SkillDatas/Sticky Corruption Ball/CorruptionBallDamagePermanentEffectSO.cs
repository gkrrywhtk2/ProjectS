using UnityEngine;

[CreateAssetMenu(
    fileName = "CorruptionBallDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/Sticky Corruption Ball/Damage Bonus")]
public class CorruptionBallDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float damageBonusPercent = 10f;

    public float DamageBonusPercent => damageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is CorruptionBallRuntimeManager corruptionBallRuntimeManager)
        {
            corruptionBallRuntimeManager.AddPermanentDamageBonusPercent(damageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[CorruptionBallDamagePermanentEffectSO] Runtime manager must be CorruptionBallRuntimeManager: {runtimeManager?.GetType().Name}");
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
