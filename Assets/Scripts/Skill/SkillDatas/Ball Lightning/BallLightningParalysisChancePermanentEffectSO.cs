using UnityEngine;

[CreateAssetMenu(
    fileName = "BallLightningParalysisChancePermanentEffect",
    menuName = "Skill/Permanent Effects/Ball Lightning/Paralysis Chance Bonus")]
public class BallLightningParalysisChancePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField, Min(0f)] private float paralysisChanceBonusPercent = 10f;

    public float ParalysisChanceBonusPercent => paralysisChanceBonusPercent;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is BallLightningRuntimeManager ballLightningRuntimeManager)
        {
            ballLightningRuntimeManager.AddPermanentParalysisChanceBonusPercent(paralysisChanceBonusPercent);
            return;
        }

        Debug.LogWarning(
            $"[BallLightningParalysisChancePermanentEffectSO] Runtime manager must be BallLightningRuntimeManager: {runtimeManager?.GetType().Name}");
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (statType != SkillStatType.Custom)
        {
            return false;
        }

        deltaValue = new SkillStatValueData(
            SkillStatValueFormat.Percent,
            paralysisChanceBonusPercent);
        return true;
    }

    void OnValidate()
    {
        paralysisChanceBonusPercent = Mathf.Max(0f, paralysisChanceBonusPercent);
    }
}
