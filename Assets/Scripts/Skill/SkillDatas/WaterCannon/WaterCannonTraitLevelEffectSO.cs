using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "WaterCannonTraitLevelEffect",
    menuName = "Skill/WaterCannon/Trait Level Effect")]
public class WaterCannonTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private bool enableWaterArrow;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public int FireCountBonus => fireCountBonus;
    public bool EnableWaterArrow => enableWaterArrow;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        attackPowerBonusPercent = Mathf.Max(0f, attackPowerBonusPercent);
        cooldownReductionPercent = Mathf.Max(0f, cooldownReductionPercent);
        fireCountBonus = Mathf.Max(0, fireCountBonus);
        requirements ??= new();
    }
}
