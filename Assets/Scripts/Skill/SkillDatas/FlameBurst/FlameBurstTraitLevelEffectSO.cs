using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "FlameBurstTraitLevelEffect",
    menuName = "Skill/FlameBurst/Trait Level Effect")]
public class FlameBurstTraitLevelEffectSO : ScriptableObject
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private int attackCountBonus;
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float rangeBonusPercent;
    [SerializeField] private bool enableIncineration;
    [SerializeField, Range(0f, 100f)] private float incinerationChanceBonusPercent;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public int AttackCountBonus => attackCountBonus;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float RangeBonusPercent => rangeBonusPercent;
    public bool EnableIncineration => enableIncineration;
    public float IncinerationChanceBonusPercent => incinerationChanceBonusPercent;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        attackCountBonus = Mathf.Max(0, attackCountBonus);
        attackPowerBonusPercent = Mathf.Max(0f, attackPowerBonusPercent);
        rangeBonusPercent = Mathf.Max(0f, rangeBonusPercent);
        incinerationChanceBonusPercent = Mathf.Clamp(incinerationChanceBonusPercent, 0f, 100f);
        requirements ??= new();
    }
}
