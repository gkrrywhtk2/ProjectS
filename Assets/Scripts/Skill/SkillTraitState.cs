using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SkillTraitState
{
    [SerializeField, Min(0)] private int skillId;
    [SerializeField] private List<TraitLevel> traits = new();

    public int SkillId => skillId;
    public IReadOnlyList<TraitLevel> Traits => traits;

    public int GetLevel(int traitId)
    {
        int index = FindTraitIndex(traitId);
        return index >= 0 ? traits[index].Level : 0;
    }

    public bool HasTraitLevelAtLeast(int traitId, int requiredLevel)
    {
        return GetLevel(traitId) >= Mathf.Max(0, requiredLevel);
    }

    public bool TrySetLevel(int traitId, int level)
    {
        int index = FindTraitIndex(traitId);
        if (index < 0)
        {
            return false;
        }

        traits[index] = traits[index].WithLevel(level);
        return true;
    }

    public void EnsureTrait(int traitId)
    {
        if (FindTraitIndex(traitId) >= 0)
        {
            return;
        }

        traits.Add(new TraitLevel(traitId, 0));
    }

    public void ResetLevels()
    {
        for (int index = 0; index < traits.Count; index++)
        {
            traits[index] = traits[index].WithLevel(0);
        }
    }

    int FindTraitIndex(int traitId)
    {
        for (int index = 0; index < traits.Count; index++)
        {
            if (traits[index].TraitId == traitId)
            {
                return index;
            }
        }

        return -1;
    }
}
