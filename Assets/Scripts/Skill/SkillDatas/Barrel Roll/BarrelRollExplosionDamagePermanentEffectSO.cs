using UnityEngine;

[CreateAssetMenu(
    fileName = "BarrelRollExplosionDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/Barrel Roll/Explosion Damage Bonus")]
public class BarrelRollExplosionDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float explosionDamageBonusPercent = 10f;

    public float ExplosionDamageBonusPercent => explosionDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BarrelRollRuntimeManager barrelRollRuntimeManager)
        {
            barrelRollRuntimeManager.AddPermanentExplosionDamageBonusPercent(explosionDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[BarrelRollExplosionDamagePermanentEffectSO] Runtime manager must be BarrelRollRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.ExplosionDamage)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            currentValue.Value * explosionDamageBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        explosionDamageBonusPercent = Mathf.Max(0f, explosionDamageBonusPercent);
    }
}
