using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct TraitNodeRequirement
{
    [SerializeField] private TraitRequirementType requirementType;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int level;
    [SerializeField] private string permanentFlagKey;

    public TraitRequirementType RequirementType => requirementType;
    public int TraitId => traitId;
    public int Level => level;
    public string PermanentFlagKey => permanentFlagKey;

    public bool IsMet(SkillTraitState skillTraitState)
    {
        return requirementType switch
        {
            TraitRequirementType.TraitLevel => skillTraitState != null && skillTraitState.HasTraitLevelAtLeast(traitId, level),
            TraitRequirementType.PermanentFlag => PermanentFlagRegistry.IsUnlocked(permanentFlagKey),
            _ => false
        };
    }
}

public enum TraitRequirementType
{
    TraitLevel = 0,
    PermanentFlag = 1
}

[CreateAssetMenu(
    fileName = "ShurikenTraitLevelEffect",
    menuName = "Skill/Shuriken/Trait Level Effect")]
public class ShurikenTraitLevelEffectSO : ScriptableObject, ISkillTraitLevelEffectNode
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
    [SerializeField] private int penetrationPlus;
    [SerializeField] private float damageBonusPerPenetrationPercent;

    public TraitPresentationData Presentation => presentation;
    public int TraitId => traitId;
    public int Level => level;
    public IReadOnlyList<TraitNodeRequirement> Requirements => requirements;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public int FireCountBonus => fireCountBonus;
    public int PenetrationPlus => penetrationPlus;
    public float DamageBonusPerPenetrationPercent => damageBonusPerPenetrationPercent;

    // One asset represents one upgrade node, such as trait 0 level 2.
    public bool Matches(int targetTraitId, int targetLevel)
    {
        return traitId == targetTraitId && level == targetLevel;
    }

    void OnValidate()
    {
        traitId = Mathf.Max(0, traitId);
        level = Mathf.Max(1, level);
        fireCountBonus = Mathf.Max(0, fireCountBonus);

        if (requirements == null)
        {
            requirements = new List<TraitNodeRequirement>();
        }
    }
}
