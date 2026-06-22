using UnityEngine;

[CreateAssetMenu(
    fileName = "WaterCannonWaterArrowDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/WaterCannon/Water Arrow Damage Bonus")]
public class WaterCannonWaterArrowDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float damageBonusPercent = 10f;

    public float DamageBonusPercent => damageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is WaterCannonRuntimeManager waterCannonRuntimeManager)
        {
            waterCannonRuntimeManager.AddPermanentWaterArrowDamageBonusPercent(damageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[WaterCannonWaterArrowDamagePermanentEffectSO] Runtime manager must be WaterCannonRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    void OnValidate()
    {
        damageBonusPercent = Mathf.Max(0f, damageBonusPercent);
    }
}
