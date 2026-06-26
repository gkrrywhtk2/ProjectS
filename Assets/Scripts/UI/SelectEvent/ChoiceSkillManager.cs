using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class ChoiceSkillManager : MonoBehaviour
{
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private SkillTraitUpgradeManager skillTraitUpgradeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private TMP_InputField testSkillIdInputField;
    [SerializeField] private RandomSkillFrame randomSkillFrame_Prefab;
    [SerializeField] private LocalizedFontManager localizedFontManager;
    [SerializeField] private Transform frameRoot;
    [SerializeField] private bool clearExistingFrames = true;
    [SerializeField] private bool deactivateWhenClosed = true;
    public GameObject thisObjectUI;

    readonly List<RandomSkillFrame> spawnedFrames = new();

    public event Action ChoiceEventClosed;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
    }

    void CacheReferences()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (skillTraitUpgradeManager == null)
        {
            skillTraitUpgradeManager = FindFirstObjectByType<SkillTraitUpgradeManager>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        }

        if (frameRoot == null)
        {
            frameRoot = transform;
        }
    }

    public void GenerateOnlySkillChoiceForTestFromInput()
    {
        if (testSkillIdInputField == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] Test skill id input field reference is missing.", this);
            return;
        }

        GenerateOnlySkillChoiceForTest(testSkillIdInputField.text);
    }

    public void GenerateOnlySkillChoiceForTest(string skillIdText)
    {
        if (!int.TryParse(skillIdText, out int skillId))
        {
            Debug.LogWarning($"[ChoiceSkillManager] Invalid test skill id: {skillIdText}", this);
            return;
        }

        GenerateOnlySkillChoiceForTest(skillId);
    }

    public void GenerateOnlySkillChoiceForTest(int skillId)
    {
        SetChoiceObjectActive(true);
        CacheReferences();

        if (skillManager == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] SkillManager reference is missing.", this);
            CloseChoiceEvent();
            return;
        }

        if (skillTraitUpgradeManager == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] SkillTraitUpgradeManager reference is missing.", this);
            CloseChoiceEvent();
            return;
        }

        if (randomSkillFrame_Prefab == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] RandomSkillFrame prefab reference is missing.", this);
            CloseChoiceEvent();
            return;
        }

        if (!skillManager.IsSkillActive(skillId) &&
            !skillManager.PrepareOnlySkillAcquireCandidateForTest(skillId))
        {
            CloseChoiceEvent();
            return;
        }

        if (clearExistingFrames)
        {
            ClearFrames(false);
        }

        IReadOnlyList<TraitUpgradeCandidate> candidates =
            skillTraitUpgradeManager.GenerateUpgradeCandidatesForSkillForTest(skillId);

        for (int index = 0; index < candidates.Count; index++)
        {
            TraitUpgradeCandidate candidate = candidates[index];
            if (!skillTraitUpgradeManager.TryGetCandidatePresentation(
                candidate,
                out SkillChoicePresentationData presentation))
            {
                Debug.LogWarning(
                    $"[ChoiceSkillManager] Missing presentation for test candidate: {candidate}.",
                    this);
                continue;
            }

            SpawnFrame(candidate, presentation);
        }

        RefreshLocalizedFonts();
        if (spawnedFrames.Count > 0)
        {
            PauseGame();
        }
        else
        {
            CloseChoiceEvent();
        }
    }

    [ContextMenu("Generate Choice Frames")]
    public void GenerateChoiceFrames()
    {
        SetChoiceObjectActive(true);
        CacheReferences();

        if (skillTraitUpgradeManager == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] SkillTraitUpgradeManager reference is missing.", this);
            CloseChoiceEvent();
            return;
        }

        if (randomSkillFrame_Prefab == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] RandomSkillFrame prefab reference is missing.", this);
            CloseChoiceEvent();
            return;
        }

        if (clearExistingFrames)
        {
            ClearFrames(false);
        }

        IReadOnlyList<TraitUpgradeCandidate> candidates = skillTraitUpgradeManager.GenerateUpgradeCandidates();
        for (int index = 0; index < candidates.Count; index++)
        {
            TraitUpgradeCandidate candidate = candidates[index];
            if (!skillTraitUpgradeManager.TryGetCandidatePresentation(
                candidate,
                out SkillChoicePresentationData presentation))
            {
                Debug.LogWarning(
                    $"[ChoiceSkillManager] Missing presentation for candidate: {candidate}",
                    this);
                continue;
            }

            SpawnFrame(candidate, presentation);
        }

        RefreshLocalizedFonts();

        if (spawnedFrames.Count > 0)
        {
            PauseGame();
        }
        else
        {
            CloseChoiceEvent();
        }
    }

    public bool ApplyCandidate(TraitUpgradeCandidate candidate)
    {
        if (skillTraitUpgradeManager == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] SkillTraitUpgradeManager reference is missing.", this);
            return false;
        }

        bool applied = skillTraitUpgradeManager.TryApplyUpgrade(candidate);
        if (applied)
        {
            if (candidate.IsTraitUpgrade)
            {
                SkillDamageRuntimeCache.RecordSkillChoice(candidate.SkillId);
            }

            ClearFrames();
        }

        return applied;
    }

    void SpawnFrame(TraitUpgradeCandidate candidate, SkillChoicePresentationData presentation)
    {
        RandomSkillFrame frame = Instantiate(randomSkillFrame_Prefab, frameRoot);
        frame.Init(candidate, presentation, this);
        if (localizedFontManager != null)
        {
            localizedFontManager.ApplyFonts(frame.transform);
        }

        spawnedFrames.Add(frame);
    }

    void RefreshLocalizedFonts()
    {
        if (localizedFontManager != null)
        {
            localizedFontManager.RefreshTargets();
        }
    }

    [ContextMenu("Clear Frames")]
    public void ClearFrames()
    {
        ClearFrames(true);
    }

    void ClearFrames(bool resumeGame)
    {
        for (int index = spawnedFrames.Count - 1; index >= 0; index--)
        {
            RandomSkillFrame frame = spawnedFrames[index];
            if (frame != null)
            {
                Destroy(frame.gameObject);
            }
        }

        spawnedFrames.Clear();

        if (resumeGame)
        {
            ResumeGame();
            CloseChoiceEvent();
        }
    }

    void CloseChoiceEvent()
    {
        if (deactivateWhenClosed)
        {
            SetChoiceObjectActive(false);
        }

        ChoiceEventClosed?.Invoke();
    }

    void SetChoiceObjectActive(bool isActive)
    {
        GameObject targetObject = thisObjectUI != null ? thisObjectUI : gameObject;
        if (targetObject.activeSelf != isActive)
        {
            targetObject.SetActive(isActive);
        }
    }

    void PauseGame()
    {
        if (gameStateManager != null)
        {
            gameStateManager.PauseGame();
        }
        else
        {
            Time.timeScale = 0f;
        }
    }

    void ResumeGame()
    {
        if (gameStateManager != null)
        {
            gameStateManager.ResumeGame();
        }
        else
        {
            Time.timeScale = 1f;
        }
    }
}
