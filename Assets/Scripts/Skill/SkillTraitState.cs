using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SkillTraitState
{
    [SerializeField, Min(0)] private int skillId;
    [SerializeField] private List<TraitLevel> traits = new();
    [SerializeField] private List<TraitLevel> acquiredTraitNodes = new();

    public int SkillId => skillId;
    public IReadOnlyList<TraitLevel> Traits => traits;
    public IReadOnlyList<TraitLevel> AcquiredTraitNodes
    {
        get
        {
            EnsureAcquiredTraitNodes();
            return acquiredTraitNodes;
        }
    }

    public int GetLevel(int traitId)
    {
        EnsureAcquiredTraitNodes();
        int maxLevel = 0;

        int index = FindTraitIndex(traitId);
        if (index >= 0)
        {
            maxLevel = traits[index].Level;
        }

        foreach (TraitLevel acquiredNode in acquiredTraitNodes)
        {
            if (acquiredNode.TraitId == traitId && acquiredNode.Level > maxLevel)
            {
                maxLevel = acquiredNode.Level;
            }
        }

        return maxLevel;
    }

    public bool HasTraitLevelAtLeast(int traitId, int requiredLevel)
    {
        return GetLevel(traitId) >= Mathf.Max(0, requiredLevel);
    }

    public bool HasAcquiredNode(int traitId, int level)
    {
        EnsureAcquiredTraitNodes();
        int requiredLevel = Mathf.Max(1, level);
        foreach (TraitLevel acquiredNode in acquiredTraitNodes)
        {
            if (acquiredNode.TraitId == traitId && acquiredNode.Level == requiredLevel)
            {
                return true;
            }
        }

        int index = FindTraitIndex(traitId);
        return index >= 0 && traits[index].Level >= requiredLevel;
    }

    public bool TryAcquireNode(int traitId, int level)
    {
        EnsureAcquiredTraitNodes();
        int acquiredLevel = Mathf.Max(1, level);
        if (HasAcquiredNode(traitId, acquiredLevel))
        {
            return false;
        }

        EnsureTrait(traitId);
        acquiredTraitNodes.Add(new TraitLevel(traitId, acquiredLevel));
        return true;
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

        EnsureAcquiredTraitNodes();
        acquiredTraitNodes.Clear();
    }

    public int GetAcquiredNodeCount()
    {
        EnsureAcquiredTraitNodes();
        int count = acquiredTraitNodes.Count;
        foreach (TraitLevel traitLevel in traits)
        {
            count += traitLevel.Level;
        }

        return count;
    }

    void EnsureAcquiredTraitNodes()
    {
        if (acquiredTraitNodes == null)
        {
            acquiredTraitNodes = new List<TraitLevel>();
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
