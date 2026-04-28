using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class DiscoBallTraitDatabase
{
    [SerializeField] private List<DiscoBallTraitLevelEffectSO> effects = new();

    public IReadOnlyList<DiscoBallTraitLevelEffectSO> Effects => effects;

    public DiscoBallTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        if (effects == null)
        {
            return null;
        }

        foreach (DiscoBallTraitLevelEffectSO effect in effects)
        {
            if (effect != null && effect.Matches(traitId, level))
            {
                return effect;
            }
        }

        return null;
    }

    public int GetMaxLevel(int traitId)
    {
        if (effects == null)
        {
            return 0;
        }

        int maxLevel = 0;
        foreach (DiscoBallTraitLevelEffectSO effect in effects)
        {
            if (effect != null && effect.TraitId == traitId && effect.Level > maxLevel)
            {
                maxLevel = effect.Level;
            }
        }

        return maxLevel;
    }

    public bool HasEffect(int traitId, int level)
    {
        return FindEffect(traitId, level) != null;
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (skillTraitState == null)
        {
            return false;
        }

        DiscoBallTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(DiscoBallTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
