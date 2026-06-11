using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class ShurikenTraitDatabase
{
    [SerializeField] private List<ShurikenTraitLevelEffectSO> effects = new();

    public IReadOnlyList<ShurikenTraitLevelEffectSO> Effects => effects;

    public ShurikenTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        if (effects == null)
        {
            return null;
        }

        foreach (ShurikenTraitLevelEffectSO effect in effects)
        {
            if (effect == null)
            {
                continue;
            }

            if (effect.Matches(traitId, level))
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

        foreach (ShurikenTraitLevelEffectSO effect in effects)
        {
            if (effect == null || effect.TraitId != traitId)
            {
                continue;
            }

            if (effect.Level > maxLevel)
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

        ShurikenTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(ShurikenTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
            if (!requirement.IsMet(skillTraitState))
            {
                return false;
            }
        }

        return true;
    }
}
