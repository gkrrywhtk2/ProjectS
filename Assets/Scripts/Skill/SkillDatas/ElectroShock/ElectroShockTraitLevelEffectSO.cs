using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ElectroShockTraitLevelEffect",
    menuName = "Skill/Electro Shock/Trait Level Effect")]
public class ElectroShockTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
{
    [Header("Node")]
    [SerializeField] private TraitPresentationData presentation;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level = 1;
    [SerializeField] private List<TraitNodeRequirement> requirements = new();

    [Header("Runtime Effect")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private float activeDurationBonus;
    [SerializeField] private float damageIntervalReductionPercent;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public float ActiveDurationBonus => activeDurationBonus;
    public float DamageIntervalReductionPercent => damageIntervalReductionPercent;

    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        activeDurationBonus = Mathf.Max(0f, activeDurationBonus);
        damageIntervalReductionPercent = Mathf.Max(0f, damageIntervalReductionPercent);

        if (requirements == null)
        {
            requirements = new List<TraitNodeRequirement>();
        }
    }
}
