using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class BarrelRollTraitDatabase
{
    [SerializeField] private List<BarrelRollTraitLevelEffectSO> effects = new();

    public IReadOnlyList<BarrelRollTraitLevelEffectSO> Effects => effects;

    public BarrelRollTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        foreach (BarrelRollTraitLevelEffectSO effect in effects)
        {
            if (effect != null && effect.Matches(traitId, level))
            {
                return effect;
            }
        }

        return null;
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (skillTraitState == null || nextLevel <= 0)
        {
            return false;
        }

        BarrelRollTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(BarrelRollTraitLevelEffectSO effect, SkillTraitState skillTraitState)
    {
        foreach (TraitNodeRequirement requirement in effect.Requirements)
        {
            if (!skillTraitState.HasTraitLevelAtLeast(requirement.TraitId, requirement.Level))
            {
                return false;
            }
        }

        return true;
    }
}
