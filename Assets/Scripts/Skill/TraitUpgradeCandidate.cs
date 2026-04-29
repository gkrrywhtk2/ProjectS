using System;
using UnityEngine;

[Serializable]
public struct TraitUpgradeCandidate
{
    public enum CandidateType
    {
        TraitUpgrade = 0,
        SkillAcquire = 1
    }

    [SerializeField] private CandidateType candidateType;
    [SerializeField, Min(0)] private int skillId;
    [SerializeField, Min(0)] private int traitId;
    [SerializeField, Min(1)] private int nextLevel;

    public CandidateType Type => candidateType;
    public int SkillId => skillId;
    public int TraitId => traitId;
    public int NextLevel => nextLevel;
    public bool IsSkillAcquire => candidateType == CandidateType.SkillAcquire;
    public bool IsTraitUpgrade => candidateType == CandidateType.TraitUpgrade;
    public bool IsValid => skillId >= 0
        && (IsSkillAcquire || (traitId >= 0 && nextLevel > 0));

    public TraitUpgradeCandidate(int skillId, int traitId, int nextLevel)
    {
        candidateType = CandidateType.TraitUpgrade;
        this.skillId = Mathf.Max(0, skillId);
        this.traitId = Mathf.Max(0, traitId);
        this.nextLevel = Mathf.Max(1, nextLevel);
    }

    public static TraitUpgradeCandidate SkillAcquire(int skillId)
    {
        return new TraitUpgradeCandidate
        {
            candidateType = CandidateType.SkillAcquire,
            skillId = Mathf.Max(0, skillId),
            traitId = 0,
            nextLevel = 1
        };
    }

    public override string ToString()
    {
        if (IsSkillAcquire)
        {
            return $"Skill {skillId} / Acquire";
        }

        return $"Skill {skillId} / Trait {traitId} / Level {nextLevel}";
    }
}
