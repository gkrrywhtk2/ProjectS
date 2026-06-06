using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class CorruptionBallTraitDatabase
{
    [SerializeField] private List<CorruptionBallTraitLevelEffectSO> effects = new();

    public IReadOnlyList<CorruptionBallTraitLevelEffectSO> Effects => effects;

    public CorruptionBallTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        foreach (CorruptionBallTraitLevelEffectSO effect in effects)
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

        CorruptionBallTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(CorruptionBallTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
