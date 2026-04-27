using System;
using UnityEngine;

[Serializable]
public struct TraitUpgradeCandidate
{
    [SerializeField, Min(0)] private int skillId;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int nextLevel;

    public int SkillId => skillId;
    public int TraitId => traitId;
    public int NextLevel => nextLevel;
    public bool IsValid => skillId >= 0 && traitId >= 0 && nextLevel > 0;

    public TraitUpgradeCandidate(int skillId, int traitId, int nextLevel)
    {
        this.skillId = Mathf.Max(0, skillId);
        this.traitId = Mathf.Max(0, traitId);
        this.nextLevel = Mathf.Max(1, nextLevel);
    }

    public override string ToString()
    {
        return $"Skill {skillId} / Trait {traitId} / Level {nextLevel}";
    }
}
