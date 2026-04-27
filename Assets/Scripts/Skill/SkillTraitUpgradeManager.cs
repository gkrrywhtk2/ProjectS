using System.Collections.Generic;
using UnityEngine;

public class SkillTraitUpgradeManager : MonoBehaviour
{
    [SerializeField, Min(1)] private int selectionCount = 3;
    [SerializeField] private List<SkillTraitState> skillTraitStates = new();
    [SerializeField] private List<MonoBehaviour> skillRuntimeManagerComponents = new();
    [SerializeField] private List<TraitUpgradeCandidate> availableCandidates = new();
    [SerializeField] private List<TraitUpgradeCandidate> currentCandidates = new();

    readonly List<TraitUpgradeCandidate> candidatePool = new();
    readonly HashSet<string> candidateKeys = new();

    public IReadOnlyList<SkillTraitState> SkillTraitStates => skillTraitStates;
    public IReadOnlyList<TraitUpgradeCandidate> AvailableCandidates => availableCandidates;
    public IReadOnlyList<TraitUpgradeCandidate> CurrentCandidates => currentCandidates;

    public IReadOnlyList<TraitUpgradeCandidate> BuildAvailableUpgradeCandidates()
    {
        availableCandidates.Clear();
        candidateKeys.Clear();

        foreach (SkillTraitState skillTraitState in skillTraitStates)
        {
            if (skillTraitState == null)
            {
                continue;
            }

            ISkillRuntimeManager runtimeManager = FindRuntimeManager(skillTraitState.SkillId);
            if (runtimeManager == null)
            {
                Debug.LogWarning(
                    $"[SkillTraitUpgradeManager] Missing runtime manager for skillId {skillTraitState.SkillId}.",
                    this);
                continue;
            }

            AddCandidatesForSkill(skillTraitState, runtimeManager, availableCandidates);
        }

        return availableCandidates;
    }

    public IReadOnlyList<TraitUpgradeCandidate> GenerateUpgradeCandidates()
    {
        BuildAvailableUpgradeCandidates();

        currentCandidates.Clear();
        candidatePool.Clear();
        candidatePool.AddRange(availableCandidates);

        Shuffle(candidatePool);

        int resultCount = Mathf.Min(selectionCount, candidatePool.Count);
        for (int index = 0; index < resultCount; index++)
        {
            currentCandidates.Add(candidatePool[index]);
        }

        return currentCandidates;
    }

    [ContextMenu("Log All Available Upgrade Candidates")]
    public void LogAllAvailableUpgradeCandidates()
    {
        IReadOnlyList<TraitUpgradeCandidate> candidates = BuildAvailableUpgradeCandidates();
        LogCandidateList("Available", candidates);
    }

    [ContextMenu("Log Random Upgrade Candidates")]
    public void LogRandomUpgradeCandidates()
    {
        IReadOnlyList<TraitUpgradeCandidate> candidates = GenerateUpgradeCandidates();
        LogCandidateList("Available", availableCandidates);
        LogCandidateList("Selected", candidates);
    }

    public bool TryApplyUpgrade(TraitUpgradeCandidate candidate)
    {
        if (!candidate.IsValid)
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] Invalid upgrade candidate: {candidate}.", this);
            return false;
        }

        SkillTraitState skillTraitState = FindSkillTraitState(candidate.SkillId);
        if (skillTraitState == null)
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Missing trait state for skillId {candidate.SkillId}.",
                this);
            return false;
        }

        int currentLevel = skillTraitState.GetLevel(candidate.TraitId);
        int expectedNextLevel = currentLevel + 1;
        if (candidate.NextLevel != expectedNextLevel)
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Stale upgrade candidate. Expected level {expectedNextLevel}, got {candidate.NextLevel}.",
                this);
            return false;
        }

        ISkillRuntimeManager runtimeManager = FindRuntimeManager(candidate.SkillId);
        if (runtimeManager == null)
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Missing runtime manager for skillId {candidate.SkillId}.",
                this);
            return false;
        }

        if (!runtimeManager.CanUpgradeTrait(skillTraitState, candidate.TraitId, candidate.NextLevel))
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] Candidate is not currently upgradeable: {candidate}.", this);
            return false;
        }

        if (!skillTraitState.TrySetLevel(candidate.TraitId, candidate.NextLevel))
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Missing traitId {candidate.TraitId} in skillId {candidate.SkillId}.",
                this);
            return false;
        }

        runtimeManager.ApplyTraitEffect(candidate.TraitId, candidate.NextLevel);
        return true;
    }

    public bool TryApplyCurrentCandidate(int index)
    {
        if (index < 0 || index >= currentCandidates.Count)
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] Candidate index is out of range: {index}.", this);
            return false;
        }

        return TryApplyUpgrade(currentCandidates[index]);
    }

    public SkillTraitState FindSkillTraitState(int skillId)
    {
        foreach (SkillTraitState skillTraitState in skillTraitStates)
        {
            if (skillTraitState != null && skillTraitState.SkillId == skillId)
            {
                return skillTraitState;
            }
        }

        return null;
    }

    void AddCandidatesForSkill(
        SkillTraitState skillTraitState,
        ISkillRuntimeManager runtimeManager,
        List<TraitUpgradeCandidate> results)
    {
        foreach (TraitLevel traitLevel in skillTraitState.Traits)
        {
            int nextLevel = traitLevel.Level + 1;
            if (!runtimeManager.CanUpgradeTrait(skillTraitState, traitLevel.TraitId, nextLevel))
            {
                continue;
            }

            string candidateKey = $"{skillTraitState.SkillId}:{traitLevel.TraitId}";
            if (!candidateKeys.Add(candidateKey))
            {
                continue;
            }

            results.Add(new TraitUpgradeCandidate(
                skillTraitState.SkillId,
                traitLevel.TraitId,
                nextLevel));
        }
    }

    ISkillRuntimeManager FindRuntimeManager(int skillId)
    {
        foreach (MonoBehaviour component in skillRuntimeManagerComponents)
        {
            if (component == null)
            {
                continue;
            }

            if (component is not ISkillRuntimeManager runtimeManager)
            {
                Debug.LogWarning(
                    $"[SkillTraitUpgradeManager] {component.name} does not implement ISkillRuntimeManager.",
                    component);
                continue;
            }

            if (runtimeManager.SkillId == skillId)
            {
                return runtimeManager;
            }
        }

        return null;
    }

    void LogCandidateList(string label, IReadOnlyList<TraitUpgradeCandidate> candidates)
    {
        if (candidates == null || candidates.Count == 0)
        {
            Debug.Log($"[SkillTraitUpgradeManager] {label} candidates: 0.", this);
            return;
        }

        Debug.Log($"[SkillTraitUpgradeManager] {label} candidates: {candidates.Count}.", this);
        for (int index = 0; index < candidates.Count; index++)
        {
            Debug.Log($"[SkillTraitUpgradeManager] {label} {index + 1}: {candidates[index]}", this);
        }
    }

    static void Shuffle(List<TraitUpgradeCandidate> candidates)
    {
        for (int index = candidates.Count - 1; index > 0; index--)
        {
            int swapIndex = Random.Range(0, index + 1);
            (candidates[index], candidates[swapIndex]) = (candidates[swapIndex], candidates[index]);
        }
    }
}
