#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using UnityEngine;

public sealed class BossLevelTestSkillRuntime : MonoBehaviour, ISkillRuntimeManager
{
    public bool HasCandidates = true;
    public int AppliedCount { get; private set; }
    public int SkillId => 0;
    public bool IsActive { get; private set; }
    public bool IsSkillRunning => false;
    public float CooldownDuration => 1f;
    public float CooldownRemaining => 0f;
    public void SetActive(bool value) => IsActive = value;
    public void CollectTraitUpgradeCandidates(SkillTraitState state, List<TraitUpgradeCandidate> results)
    {
        if (HasCandidates)
            results.Add(new TraitUpgradeCandidate(0, 0, state.GetAcquiredNodeCount() + 1));
    }
    public bool CanUpgradeTrait(SkillTraitState state, int traitId, int nextLevel) =>
        !state.HasAcquiredNode(traitId, nextLevel);
    public bool TryGetTraitPresentation(int traitId, int level, out TraitPresentationData presentation)
    {
        presentation = default;
        return true;
    }
    public void ApplyTraitEffect(int traitId, int level) => AppliedCount++;
}
#endif
