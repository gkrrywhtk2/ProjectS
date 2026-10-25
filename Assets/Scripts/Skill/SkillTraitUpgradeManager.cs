using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public struct TraitRankWeight
{
    [SerializeField] private TraitRank rank;
    [SerializeField, Min(0f)] private float weight;

    public TraitRank Rank => rank;
    public float Weight => weight;

    public TraitRankWeight(TraitRank rank, float weight)
    {
        this.rank = rank;
        this.weight = Mathf.Max(0f, weight);
    }
}

public class SkillTraitUpgradeManager : MonoBehaviour
{
    [SerializeField, Min(1)] private int selectionCount = 3;
    [SerializeField, Min(1)] private int maxActiveSkillCount = 5;
    [SerializeField] private List<TraitRankWeight> traitRankWeights = new()
    {
        new TraitRankWeight(TraitRank.Normal, 55f),
        new TraitRankWeight(TraitRank.Rare, 30f),
        new TraitRankWeight(TraitRank.Epic, 13f),
        new TraitRankWeight(TraitRank.Legend, 2f)
    };
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private List<SkillTraitState> skillTraitStates = new();
    [SerializeField] private List<TraitUpgradeCandidate> availableCandidates = new();
    [SerializeField] private List<TraitUpgradeCandidate> currentCandidates = new();

    readonly List<TraitUpgradeCandidate> candidatePool = new();
    readonly List<TraitUpgradeCandidate> acquireCandidatePool = new();
    readonly List<TraitUpgradeCandidate> traitCandidatePool = new();
    readonly List<TraitUpgradeCandidate> matchingRankCandidatePool = new();
    readonly List<TraitUpgradeCandidate> fallbackCandidatePool = new();
    readonly List<TraitUpgradeCandidate> collectedTraitCandidatePool = new();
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
        return GenerateUpgradeCandidates(false, TraitRank.Normal);
    }

    public IReadOnlyList<TraitUpgradeCandidate> GenerateUpgradeCandidatesForRankForTest(TraitRank forcedRank)
    {
        return GenerateUpgradeCandidates(true, forcedRank);
    }

    IReadOnlyList<TraitUpgradeCandidate> GenerateUpgradeCandidates(bool useForcedRank, TraitRank forcedRank)
    {
        BuildAvailableUpgradeCandidates();

        currentCandidates.Clear();
        candidatePool.Clear();
        acquireCandidatePool.Clear();
        traitCandidatePool.Clear();

        candidatePool.AddRange(availableCandidates);
        Shuffle(candidatePool);

        SplitCandidatePool(candidatePool, acquireCandidatePool, traitCandidatePool);
        AddSkillAcquireCandidatesForChoice();

        int remainingTraitSlots = selectionCount - currentCandidates.Count;
        if (remainingTraitSlots > 0 && traitCandidatePool.Count > 0)
        {
            TraitRank selectedRank = useForcedRank ? forcedRank : SelectTraitRankForChoice();
            AddTraitCandidatesForChoice(selectedRank, remainingTraitSlots);
        }

        // Rank preferences must not hide usable acquisition choices when a
        // small unlocked pool cannot provide enough trait choices.
        if (currentCandidates.Count < selectionCount)
            AddRandomCandidates(candidatePool, selectionCount - currentCandidates.Count);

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

        if (skillTraitState.HasAcquiredNode(candidate.TraitId, candidate.NextLevel))
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Trait node is already acquired: {candidate}.",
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

        if (!skillTraitState.TryAcquireNode(candidate.TraitId, candidate.NextLevel))
        {
            Debug.LogWarning(
                $"[SkillTraitUpgradeManager] Failed to acquire trait node: {candidate}.",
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
        return skillTraitState.GetAcquiredNodeCount();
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
        collectedTraitCandidatePool.Clear();
        runtimeManager.CollectTraitUpgradeCandidates(skillTraitState, collectedTraitCandidatePool);

        foreach (TraitUpgradeCandidate candidate in collectedTraitCandidatePool)
        {
            if (!candidate.IsTraitUpgrade)
            {
                continue;
            }

            string candidateKey = $"trait:{candidate.SkillId}:{candidate.TraitId}:{candidate.NextLevel}";
            if (!candidateKeys.Add(candidateKey))
            {
                continue;
            }

            results.Add(candidate);
        }
    }

    static void SplitCandidatePool(
        IReadOnlyList<TraitUpgradeCandidate> source,
        List<TraitUpgradeCandidate> acquireCandidates,
        List<TraitUpgradeCandidate> traitCandidates)
    {
        acquireCandidates.Clear();
        traitCandidates.Clear();

        foreach (TraitUpgradeCandidate candidate in source)
        {
            if (candidate.IsSkillAcquire)
            {
                acquireCandidates.Add(candidate);
                continue;
            }

            if (candidate.IsTraitUpgrade)
            {
                traitCandidates.Add(candidate);
            }
        }
    }

    void AddSkillAcquireCandidatesForChoice()
    {
        if (selectionCount <= 0 || acquireCandidatePool.Count <= 0)
        {
            return;
        }

        int maxAcquireSlots = Mathf.Min(Mathf.Min(3, selectionCount), acquireCandidatePool.Count);
        int acquireSlotCount = Random.Range(1, maxAcquireSlots + 1);
        AddRandomCandidates(acquireCandidatePool, acquireSlotCount);
    }

    TraitRank SelectTraitRankForChoice()
    {
        float totalWeight = 0f;
        foreach (TraitRankWeight rankWeight in traitRankWeights)
        {
            totalWeight += Mathf.Max(0f, rankWeight.Weight);
        }

        if (totalWeight <= 0f)
        {
            return TraitRank.Normal;
        }

        float roll = Random.Range(0f, totalWeight);
        foreach (TraitRankWeight rankWeight in traitRankWeights)
        {
            float weight = Mathf.Max(0f, rankWeight.Weight);
            if (weight <= 0f)
            {
                continue;
            }

            if (roll < weight)
            {
                return rankWeight.Rank;
            }

            roll -= weight;
        }

        return TraitRank.Normal;
    }

    void AddTraitCandidatesForChoice(TraitRank selectedRank, int targetCount)
    {
        AddTraitCandidatesByRank(selectedRank, targetCount);

        for (int rankValue = (int)selectedRank - 1;
             currentCandidates.Count < selectionCount && rankValue >= (int)TraitRank.Normal;
             rankValue--)
        {
            AddTraitCandidatesByRank((TraitRank)rankValue, targetCount);
        }

        if (currentCandidates.Count < selectionCount)
        {
            AddRandomCandidates(traitCandidatePool, targetCount);
        }
    }

    void AddTraitCandidatesByRank(TraitRank rank, int targetCount)
    {
        matchingRankCandidatePool.Clear();

        foreach (TraitUpgradeCandidate candidate in traitCandidatePool)
        {
            if (currentCandidates.Contains(candidate))
            {
                continue;
            }

            if (TryGetCandidateRank(candidate, out TraitRank candidateRank) && candidateRank == rank)
            {
                matchingRankCandidatePool.Add(candidate);
            }
        }

        AddRandomCandidates(matchingRankCandidatePool, targetCount);
    }

    void AddRandomCandidates(List<TraitUpgradeCandidate> source, int targetCount)
    {
        if (targetCount <= 0 || source.Count <= 0)
        {
            return;
        }

        int targetSelectionCount = Mathf.Min(selectionCount, currentCandidates.Count + targetCount);
        fallbackCandidatePool.Clear();
        fallbackCandidatePool.AddRange(source);
        Shuffle(fallbackCandidatePool);

        for (int index = 0;
             currentCandidates.Count < targetSelectionCount && index < fallbackCandidatePool.Count;
             index++)
        {
            TraitUpgradeCandidate candidate = fallbackCandidatePool[index];
            if (currentCandidates.Contains(candidate))
            {
                continue;
            }

            currentCandidates.Add(candidate);
        }
    }

    bool TryGetCandidateRank(TraitUpgradeCandidate candidate, out TraitRank rank)
    {
        rank = TraitRank.Normal;

        if (!candidate.IsTraitUpgrade)
        {
            return false;
        }

        if (!TryGetCandidatePresentation(candidate, out SkillChoicePresentationData presentation))
        {
            return false;
        }

        rank = presentation.Rank;
        return true;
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
