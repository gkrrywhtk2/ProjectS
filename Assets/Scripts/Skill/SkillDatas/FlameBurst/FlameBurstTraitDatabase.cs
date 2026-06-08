using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class FlameBurstTraitDatabase
{
    [SerializeField] private List<FlameBurstTraitLevelEffectSO> effects = new();

    public IReadOnlyList<FlameBurstTraitLevelEffectSO> Effects => effects;

    public FlameBurstTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        foreach (FlameBurstTraitLevelEffectSO effect in effects)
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

        FlameBurstTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(FlameBurstTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
