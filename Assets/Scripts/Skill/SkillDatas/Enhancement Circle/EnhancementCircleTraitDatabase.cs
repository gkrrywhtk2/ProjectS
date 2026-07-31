using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class EnhancementCircleTraitDatabase
{
    [SerializeField] private List<EnhancementCircleTraitLevelEffectSO> effects = new();

    public IReadOnlyList<EnhancementCircleTraitLevelEffectSO> Effects => effects;

    public EnhancementCircleTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        if (effects == null)
        {
            return null;
        }

        foreach (EnhancementCircleTraitLevelEffectSO effect in effects)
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

        EnhancementCircleTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    static bool AreRequirementsMet(EnhancementCircleTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
