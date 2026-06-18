using UnityEngine;

[CreateAssetMenu(
    fileName = "BallLightningPlazmaBallDamagePermanentEffect",
    menuName = "Skill/Permanent Effects/Ball Lightning/PlazmaBall Damage Bonus")]
public class BallLightningPlazmaBallDamagePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float damageBonusPercent = 10f;

    public float DamageBonusPercent => damageBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BallLightningRuntimeManager ballLightningRuntimeManager)
        {
            ballLightningRuntimeManager.AddPermanentPlazmaBallDamageBonusPercent(damageBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[BallLightningPlazmaBallDamagePermanentEffectSO] Runtime manager must be BallLightningRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    void OnValidate()
    {
        damageBonusPercent = Mathf.Max(0f, damageBonusPercent);
    }
}
