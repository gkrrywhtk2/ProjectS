using UnityEngine;

[CreateAssetMenu(
    fileName = "FireBallProjectileDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/FireBall/Projectile Damage Bonus")]
public class FireBallProjectileDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float projectileDamageBonusPercent = 10f;

    public float ProjectileDamageBonusPercent => projectileDamageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is FireBallRuntimeManager fireBallRuntimeManager)
        {
            fireBallRuntimeManager.AddPermanentProjectileDamageBonusPercent(projectileDamageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[FireBallProjectileDamagePermanentEffectSO] Runtime manager must be FireBallRuntimeManager: {runtimeManager?.GetType().Name}");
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
            currentValue.Value * projectileDamageBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        projectileDamageBonusPercent = Mathf.Max(0f, projectileDamageBonusPercent);
    }
}
