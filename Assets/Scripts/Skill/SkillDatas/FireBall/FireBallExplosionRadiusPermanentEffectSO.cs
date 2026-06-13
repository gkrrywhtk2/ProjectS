using UnityEngine;

[CreateAssetMenu(
    fileName = "FireBallExplosionRadiusPermanentEffect",
    menuName = "Skill/Permanent Effects/FireBall/Explosion Radius Bonus")]
public class FireBallExplosionRadiusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float explosionRadiusBonusPercent = 10f;

    public float ExplosionRadiusBonusPercent => explosionRadiusBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is FireBallRuntimeManager fireBallRuntimeManager)
        {
            fireBallRuntimeManager.AddPermanentExplosionRadiusBonusPercent(explosionRadiusBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[FireBallExplosionRadiusPermanentEffectSO] Runtime manager must be FireBallRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Range)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            currentValue.Format,
            currentValue.Value * explosionRadiusBonusPercent / 100f,
            currentValue.DecimalPlaces);
        return true;
    }

    void OnValidate()
    {
        explosionRadiusBonusPercent = Mathf.Max(0f, explosionRadiusBonusPercent);
    }
}
