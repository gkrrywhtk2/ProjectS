using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class BallLightningTraitDatabase
{
    [SerializeField] private List<BallLightningTraitLevelEffectSO> effects = new();

    public IReadOnlyList<BallLightningTraitLevelEffectSO> Effects => effects;

    public BallLightningTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        foreach (BallLightningTraitLevelEffectSO effect in effects)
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

        BallLightningTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(BallLightningTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
