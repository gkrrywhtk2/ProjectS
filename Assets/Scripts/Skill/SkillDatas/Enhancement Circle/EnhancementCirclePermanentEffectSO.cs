using UnityEngine;

public enum EnhancementCirclePermanentBonusType
{
    AttackPower,
    AttackSpeed,
    CriticalChance,
    CriticalDamage,
    Duration,
    CooldownReduction
}

[CreateAssetMenu(
    fileName = "EnhancementCirclePermanentEffect",
    menuName = "Skill/Enhancement Circle/Permanent Effect")]
public class EnhancementCirclePermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField] private EnhancementCirclePermanentBonusType bonusType;
    [SerializeField, Min(0f)] private float bonusAmount;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        if (runtimeManager is not EnhancementCircleRuntimeManager enhancementCircleRuntimeManager)
        {
            Debug.LogWarning(
                $"[EnhancementCirclePermanentEffectSO] Runtime manager must be EnhancementCircleRuntimeManager: {runtimeManager?.GetType().Name}");
            return;
        }

        switch (bonusType)
        {
            case EnhancementCirclePermanentBonusType.AttackPower:
                enhancementCircleRuntimeManager.AddPermanentAttackPowerBonusPercent(bonusAmount);
                break;
            case EnhancementCirclePermanentBonusType.AttackSpeed:
                enhancementCircleRuntimeManager.AddPermanentAttackSpeedBonusPercent(bonusAmount);
                break;
            case EnhancementCirclePermanentBonusType.CriticalChance:
                enhancementCircleRuntimeManager.AddPermanentCriticalChanceBonusPercent(bonusAmount);
                break;
            case EnhancementCirclePermanentBonusType.CriticalDamage:
                enhancementCircleRuntimeManager.AddPermanentCriticalDamageBonusPercent(bonusAmount);
                break;
            case EnhancementCirclePermanentBonusType.Duration:
                enhancementCircleRuntimeManager.AddPermanentDurationBonus(bonusAmount);
                break;
            case EnhancementCirclePermanentBonusType.CooldownReduction:
                enhancementCircleRuntimeManager.AddPermanentCooldownReductionPercent(bonusAmount);
                break;
        }
    }

    public override bool TryGetStatPreviewDelta(
        SkillStatType statType,
        SkillStatValueData currentValue,
        out SkillStatValueData deltaValue)
    {
        deltaValue = default;
        if (!MatchesSkillStatType(statType))
        {
            return false;
        }

        if (bonusType == EnhancementCirclePermanentBonusType.CooldownReduction)
        {
            deltaValue = new SkillStatValueData(
                currentValue.Format,
                -(currentValue.Value * bonusAmount / 100f),
                currentValue.DecimalPlaces);
            return true;
        }

        SkillStatValueFormat format = bonusType == EnhancementCirclePermanentBonusType.Duration
            ? SkillStatValueFormat.Seconds
            : SkillStatValueFormat.Percent;
        deltaValue = new SkillStatValueData(format, bonusAmount, currentValue.DecimalPlaces);
        return true;
    }

    bool MatchesSkillStatType(SkillStatType statType)
    {
        return bonusType switch
        {
            EnhancementCirclePermanentBonusType.AttackPower => statType == SkillStatType.AttackPowerEnhance,
            EnhancementCirclePermanentBonusType.AttackSpeed => statType == SkillStatType.AttackSpeedEnhance,
            EnhancementCirclePermanentBonusType.CriticalChance => statType == SkillStatType.CriticalChanceEnhance,
            EnhancementCirclePermanentBonusType.CriticalDamage => statType == SkillStatType.CriticalDamageEnhance,
            EnhancementCirclePermanentBonusType.Duration => statType == SkillStatType.Duration,
            EnhancementCirclePermanentBonusType.CooldownReduction => statType == SkillStatType.Cooldown,
            _ => false
        };
    }

    void OnValidate()
    {
        bonusAmount = Mathf.Max(0f, bonusAmount);
    }
}
