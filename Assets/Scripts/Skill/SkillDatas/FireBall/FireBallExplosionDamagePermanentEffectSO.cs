using UnityEngine;

[CreateAssetMenu(
    fileName = "FireBallExplosionDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/FireBall/Explosion Damage Bonus")]
public class FireBallExplosionDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float explosionDamageBonusPercent = 10f;

    public float ExplosionDamageBonusPercent => explosionDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is FireBallRuntimeManager fireBallRuntimeManager)
        {
            fireBallRuntimeManager.AddPermanentExplosionDamageBonusPercent(explosionDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[FireBallExplosionDamagePermanentEffectSO] Runtime manager must be FireBallRuntimeManager: {runtimeManager?.GetType().Name}");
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
