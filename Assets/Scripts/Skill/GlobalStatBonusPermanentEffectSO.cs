using UnityEngine;

public enum GlobalStatBonusType
{
    AttackPower,
    AttackSpeed,
    CriticalChance,
    CriticalDamage
}

[CreateAssetMenu(
    fileName = "GlobalStatBonusPermanentEffect",
    menuName = "Skill/Permanent Effects/Global Stat Bonus")]
public class GlobalStatBonusPermanentEffectSO : SkillPermanentEffectSO
{
    [SerializeField] private GlobalStatBonusType statType;
    [SerializeField, Min(0f)] private float bonusAmount = 1f;

    public GlobalStatBonusType StatType => statType;
    public float BonusAmount => bonusAmount;

    public override void Apply(ISkillRuntimeManager runtimeManager)
    {
        GlobalStat globalStat = FindFirstObjectByType<GlobalStat>();
        if (globalStat == null)
        {
            Debug.LogWarning("[GlobalStatBonusPermanentEffectSO] GlobalStat is missing in the scene.");
            return;
        }

        switch (statType)
        {
            case GlobalStatBonusType.AttackPower:
                globalStat.AddPermanentBonusStats(bonusAmount, 0f, 0f, 0f);
                break;
            case GlobalStatBonusType.AttackSpeed:
                globalStat.AddPermanentBonusStats(0f, bonusAmount, 0f, 0f);
                break;
            case GlobalStatBonusType.CriticalChance:
                globalStat.AddPermanentBonusStats(0f, 0f, bonusAmount, 0f);
                break;
            case GlobalStatBonusType.CriticalDamage:
                globalStat.AddPermanentBonusStats(0f, 0f, 0f, bonusAmount);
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

        SkillStatValueFormat format = this.statType == GlobalStatBonusType.AttackPower
            ? SkillStatValueFormat.Number
            : SkillStatValueFormat.Percent;

        deltaValue = new SkillStatValueData(format, bonusAmount, currentValue.DecimalPlaces);
        return true;
    }

    bool MatchesSkillStatType(SkillStatType skillStatType)
    {
        return statType switch
        {
            GlobalStatBonusType.AttackPower => skillStatType == SkillStatType.AttackPower,
            GlobalStatBonusType.AttackSpeed => skillStatType == SkillStatType.AttackSpeed,
            GlobalStatBonusType.CriticalChance => skillStatType == SkillStatType.CriticalChance,
            GlobalStatBonusType.CriticalDamage => skillStatType == SkillStatType.CriticalDamage,
            _ => false
        };
    }

    void OnValidate()
    {
        bonusAmount = Mathf.Max(0f, bonusAmount);
    }
}
