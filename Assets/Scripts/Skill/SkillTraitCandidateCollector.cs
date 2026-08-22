using System;
using System.Collections.Generic;

public static class SkillTraitCandidateCollector
{
    public static void Collect<T>(
        int skillId,
        SkillTraitState skillTraitState,
        IEnumerable<T> effects,
        List<TraitUpgradeCandidate> results,
        Func<SkillTraitState, int, int, bool> canUpgradeTrait)
        where T : class, ISkillTraitLevelEffectNode
    {
        if (effects == null || results == null || canUpgradeTrait == null)
        {
            return;
        }

        foreach (T effect in effects)
        {
            if (effect == null)
            {
                continue;
            }

            if (skillTraitState != null && skillTraitState.HasAcquiredNode(effect.TraitId, effect.Level))
            {
                continue;
            }

            if (!canUpgradeTrait(skillTraitState, effect.TraitId, effect.Level))
            {
                continue;
            }

            results.Add(new TraitUpgradeCandidate(skillId, effect.TraitId, effect.Level));
        }
    }
}
