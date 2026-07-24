using System.Collections.Generic;
using UnityEngine;

public class SkillTraitUpgradeManager : MonoBehaviour
{
    [SerializeField, Min(1)] private int selectionCount = 3;
    [SerializeField, Min(1)] private int maxActiveSkillCount = 5;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private List<SkillTraitState> skillTraitStates = new();
    [SerializeField] private List<TraitUpgradeCandidate> availableCandidates = new();
    [SerializeField] private List<TraitUpgradeCandidate> currentCandidates = new();

    readonly List<TraitUpgradeCandidate> candidatePool = new();
    readonly HashSet<string> candidateKeys = new();

    public IReadOnlyList<SkillTraitState> SkillTraitStates => skillTraitStates;
    public IReadOnlyList<TraitUpgradeCandidate> AvailableCandidates => availableCandidates;
    public IReadOnlyList<TraitUpgradeCandidate> CurrentCandidates => currentCandidates;

    void Reset()
    {
        CacheReferences();
    }

    void Awake()
    {
        CacheReferences();
    }

    public IReadOnlyList<TraitUpgradeCandidate> BuildAvailableUpgradeCandidates()
    {
        availableCandidates.Clear();
        candidateKeys.Clear();
        bool canAcquireMoreSkills = CanAcquireMoreSkills();

        foreach (SkillTraitState skillTraitState in skillTraitStates)
        {
            if (skillTraitState == null)
            {
                continue;
            }

            if (!IsSkillUnlocked(skillTraitState.SkillId))
            {
                continue;
            }

            if (!IsSkillActive(skillTraitState.SkillId))
            {
                if (canAcquireMoreSkills)
                {
                    AddSkillAcquireCandidate(skillTraitState.SkillId, availableCandidates);
                }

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

    public void ResetRuntimeState()
    {
        foreach (SkillTraitState skillTraitState in skillTraitStates)
        {
            skillTraitState?.ResetLevels();
        }

        availableCandidates.Clear();
        currentCandidates.Clear();
        candidatePool.Clear();
        candidateKeys.Clear();
    }

    public IReadOnlyList<TraitUpgradeCandidate> GenerateUpgradeCandidates()
    {
        BuildAvailableUpgradeCandidates();

        currentCandidates.Clear();
        candidatePool.Clear();

        candidatePool.AddRange(availableCandidates);
        Shuffle(candidatePool);

        if (selectionCount > 0 && TryTakeSkillAcquireCandidate(candidatePool, out TraitUpgradeCandidate acquireCandidate))
        {
            currentCandidates.Add(acquireCandidate);
        }

        int resultCount = Mathf.Min(selectionCount, candidatePool.Count);
        for (int index = 0; currentCandidates.Count < selectionCount && index < resultCount; index++)
        {
            currentCandidates.Add(candidatePool[index]);
        }

        Shuffle(currentCandidates);

        return currentCandidates;
    }

    public IReadOnlyList<TraitUpgradeCandidate> GenerateUpgradeCandidatesForSkillForTest(int skillId)
    {
        availableCandidates.Clear();
        currentCandidates.Clear();
        candidatePool.Clear();
        candidateKeys.Clear();

        if (!IsSkillUnlocked(skillId))
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] SkillId {skillId} is locked.", this);
            return currentCandidates;
        }

        if (!IsSkillActive(skillId))
        {
            if (CanAcquireMoreSkills())
            {
                AddSkillAcquireCandidate(skillId, candidatePool);
            }
        }
        else
        {
            SkillTraitState skillTraitState = FindSkillTraitState(skillId);
            if (skillTraitState == null)
            {
                Debug.LogWarning(
                    $"[SkillTraitUpgradeManager] Missing trait state for test skillId {skillId}.",
                    this);
                return currentCandidates;
            }

            ISkillRuntimeManager runtimeManager = FindRuntimeManager(skillId);
            if (runtimeManager == null)
            {
                Debug.LogWarning(
                    $"[SkillTraitUpgradeManager] Missing runtime manager for test skillId {skillId}.",
                    this);
                return currentCandidates;
            }

            AddCandidatesForSkill(skillTraitState, runtimeManager, candidatePool);
        }

        availableCandidates.AddRange(candidatePool);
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

        if (candidate.IsSkillAcquire)
        {
            return TryApplySkillAcquire(candidate.SkillId);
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

        if (!IsSkillActive(candidate.SkillId))
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] SkillId {candidate.SkillId} must be acquired before upgrading traits.",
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

    public bool TryGetSkillAcquirePresentation(
        TraitUpgradeCandidate candidate,
        out SkillAcquirePresentationData presentation)
    {
        presentation = default;

        if (!candidate.IsSkillAcquire)
        {
            return false;
        }

        SkillDefinitionSO skillDefinition = FindSkillDefinition(candidate.SkillId);
        if (skillDefinition == null)
        {
            return false;
        }

        presentation = skillDefinition.AcquirePresentation;
        return true;
    }

    public SkillDefinitionSO FindSkillDefinition(int skillId)
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return null;
        }

        return skillManager.FindSkillDefinition(skillId);
    }

    public bool TryGetCandidatePresentation(
        TraitUpgradeCandidate candidate,
        out SkillChoicePresentationData presentation)
    {
        presentation = default;

        if (!candidate.IsValid)
        {
            return false;
        }

        if (candidate.IsSkillAcquire)
        {
            SkillDefinitionSO skillDefinition = FindSkillDefinition(candidate.SkillId);
            if (skillDefinition == null)
            {
                return false;
            }

            SkillAcquirePresentationData acquirePresentation = skillDefinition.AcquirePresentation;
            presentation = new SkillChoicePresentationData(
                skillDefinition.Icon,
                skillDefinition.IconColor,
                acquirePresentation.PresentationType,
                acquirePresentation.Title,
                acquirePresentation.Description,
                acquirePresentation.HighlightValue,
                acquirePresentation.HighlightValues,
                "New!",
                acquirePresentation.Rank);

            return true;
        }

        ISkillRuntimeManager runtimeManager = FindRuntimeManager(candidate.SkillId);
        if (runtimeManager == null)
        {
            return false;
        }

        SkillDefinitionSO traitSkillDefinition = FindSkillDefinition(candidate.SkillId);
        if (traitSkillDefinition == null)
        {
            return false;
        }

        SkillTraitState skillTraitState = FindSkillTraitState(candidate.SkillId);
        if (skillTraitState == null)
        {
            return false;
        }

        if (!runtimeManager.TryGetTraitPresentation(
            candidate.TraitId,
            candidate.NextLevel,
            out TraitPresentationData traitPresentation))
        {
            return false;
        }

        int currentCount = GetSkillTraitUpgradeCount(skillTraitState);
        presentation = new SkillChoicePresentationData(
            traitSkillDefinition.Icon,
            traitSkillDefinition.IconColor,
            traitPresentation.PresentationType,
            traitPresentation.Title,
            traitPresentation.Description,
            traitPresentation.HighlightValue,
            traitPresentation.HighlightValues,
            $"{currentCount} >> {currentCount + 1}",
            traitPresentation.Rank);

        return true;
    }

    bool TryApplySkillAcquire(int skillId)
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return false;
        }

        if (!skillManager.IsSkillUnlocked(skillId))
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] Cannot acquire locked skillId {skillId}.", this);
            return false;
        }

        if (skillManager.IsSkillActive(skillId))
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] SkillId {skillId} is already active.", this);
            return false;
        }

        if (!CanAcquireMoreSkills())
        {
            Debug.LogWarning($"[SkillTraitUpgradeManager] Cannot acquire skillId {skillId}; active skill limit is {maxActiveSkillCount}.", this);
            return false;
        }

        bool didActivate = skillManager.SetSkillActive(skillId, true);
        if (didActivate)
        {
            SkillFrame_s_Manager skillFrameManager = FindFirstObjectByType<SkillFrame_s_Manager>();
            skillFrameManager?.Refresh();
        }

        return didActivate;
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

    public int GetSkillTraitUpgradeCount(int skillId)
    {
        SkillTraitState skillTraitState = FindSkillTraitState(skillId);
        return skillTraitState != null
            ? GetSkillTraitUpgradeCount(skillTraitState)
            : 0;
    }

    static int GetSkillTraitUpgradeCount(SkillTraitState skillTraitState)
    {
        int count = 0;
        foreach (TraitLevel traitLevel in skillTraitState.Traits)
        {
            count += traitLevel.Level;
        }

        return count;
    }

    void AddSkillAcquireCandidate(int skillId, List<TraitUpgradeCandidate> results)
    {
        string candidateKey = $"acquire:{skillId}";
        if (!candidateKeys.Add(candidateKey))
        {
            return;
        }

        results.Add(TraitUpgradeCandidate.SkillAcquire(skillId));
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

            string candidateKey = $"trait:{skillTraitState.SkillId}:{traitLevel.TraitId}";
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

    static bool TryTakeSkillAcquireCandidate(
        List<TraitUpgradeCandidate> candidates,
        out TraitUpgradeCandidate acquireCandidate)
    {
        for (int index = 0; index < candidates.Count; index++)
        {
            if (!candidates[index].IsSkillAcquire)
            {
                continue;
            }

            acquireCandidate = candidates[index];
            candidates.RemoveAt(index);
            return true;
        }

        acquireCandidate = default;
        return false;
    }

    ISkillRuntimeManager FindRuntimeManager(int skillId)
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return null;
        }

        return skillManager.FindRuntimeManager(skillId);
    }

    bool CanAcquireMoreSkills()
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return false;
        }

        return skillManager.GetActiveSkillCount() < maxActiveSkillCount;
    }

    bool IsSkillUnlocked(int skillId)
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return false;
        }

        return skillManager.IsSkillUnlocked(skillId);
    }

    bool IsSkillActive(int skillId)
    {
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[SkillTraitUpgradeManager] SkillManager reference is missing.", this);
            return false;
        }

        return skillManager.IsSkillActive(skillId);
    }

    void CacheReferences()
    {
        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }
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
