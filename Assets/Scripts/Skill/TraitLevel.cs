using System;
using UnityEngine;

[Serializable]
public struct TraitLevel
{
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(0)] private int level;

    public int TraitId => traitId;
    public int Level => level;

    public TraitLevel(int traitId, int level)
    {
        this.traitId = Mathf.Max(0, traitId);
        this.level = Mathf.Max(0, level);
    }

    public TraitLevel WithLevel(int newLevel)
    {
        return new TraitLevel(traitId, newLevel);
    }
}
