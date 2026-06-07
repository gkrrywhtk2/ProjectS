using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class WaterCannonTraitDatabase
{
    [SerializeField] private List<WaterCannonTraitLevelEffectSO> effects = new();

    public IReadOnlyList<WaterCannonTraitLevelEffectSO> Effects => effects;

    public WaterCannonTraitLevelEffectSO FindEffect(int traitId, int level)
    {
        foreach (WaterCannonTraitLevelEffectSO effect in effects)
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

        WaterCannonTraitLevelEffectSO effect = FindEffect(traitId, nextLevel);
        return effect != null && AreRequirementsMet(effect, skillTraitState);
    }

    public bool AreRequirementsMet(WaterCannonTraitLevelEffectSO effect, SkillTraitState skillTraitState)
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
