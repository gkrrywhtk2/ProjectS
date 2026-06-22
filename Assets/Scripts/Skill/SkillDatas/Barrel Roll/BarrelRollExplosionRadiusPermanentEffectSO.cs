using UnityEngine;

[CreateAssetMenu(
    fileName = "BarrelRollExplosionRadiusPermanentEffect",
    menuName = "Skill/Permanent Effects/Barrel Roll/Explosion Radius Bonus")]
public class BarrelRollExplosionRadiusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float explosionRadiusBonusPercent = 10f;

    public float ExplosionRadiusBonusPercent => explosionRadiusBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BarrelRollRuntimeManager barrelRollRuntimeManager)
        {
            barrelRollRuntimeManager.AddPermanentExplosionRadiusBonusPercent(explosionRadiusBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[BarrelRollExplosionRadiusPermanentEffectSO] Runtime manager must be BarrelRollRuntimeManager: {runtimeManager?.GetType().Name}");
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
