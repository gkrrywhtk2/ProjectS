using UnityEngine;

[CreateAssetMenu(
    fileName = "BallLightningPlazmaBallDurationPermanentEffect",
    menuName = "Skill/Permanent Effects/Ball Lightning/PlazmaBall Duration Bonus")]
public class BallLightningPlazmaBallDurationPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float durationBonus = 1f;

    public float DurationBonus => durationBonus;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BallLightningRuntimeManager ballLightningRuntimeManager)
        {
            ballLightningRuntimeManager.AddPermanentPlazmaBallLifeTimeBonus(durationBonus);
            return;
        }

        Debug.LogWarning(
            $"[BallLightningPlazmaBallDurationPermanentEffectSO] Runtime manager must be BallLightningRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    void OnValidate()
    {
        durationBonus = Mathf.Max(0f, durationBonus);
    }
}
