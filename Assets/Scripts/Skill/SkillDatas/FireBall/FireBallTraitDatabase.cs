using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class FireBallTraitDatabase
{
    [SerializeField] private List<FireBallTraitLevelEffectSO> effects = new();

    public IReadOnlyList<FireBallTraitLevelEffectSO> Effects => effects;

    public FireBallTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        if (effects == null)
        {
            return null;
        }

        foreach (FireBallTraitLevelEffectSO effect in effects)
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
        if (skillTraitState == null)
        {
            return false;
        }

        FireBallTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(FireBallTraitLevelEffectSO effect, SkillTraitState skillTraitState)
    {
        if (effect == null || skillTraitState == null)
        {
            return false;
        }

        IReadOnlyList<TraitNodeRequirement> requirements = effect.Requirements;
        if (requirements == null)
        {
            return true;
        }

        foreach (TraitNodeRequirement requirement in requirements)
        {
            if (!skillTraitState.HasTraitLevelAtLeast(requirement.TraitId, requirement.Level))
            {
                return false;
            }
        }

        return true;
    }
}
