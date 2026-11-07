using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public enum SkillChoiceResolution
{
    Applied,
    Unavailable,
    Canceled
}

public class ChoiceSkillManager : MonoBehaviour
{
    const string RerollTextTable = "ToastMessage";
    const string RerollTextKey = "skill_choice.reroll.remaining";

    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private SkillTraitUpgradeManager skillTraitUpgradeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private MonsterManager monsterManager;
    [SerializeField] private TMP_InputField testSkillIdInputField;
    [SerializeField] private RandomSkillFrame randomSkillFrame_Prefab;
    [SerializeField] private LocalizedFontManager localizedFontManager;
    [SerializeField] private Transform frameRoot;
    [SerializeField] private bool clearExistingFrames = true;
    [SerializeField] private bool deactivateWhenClosed = true;
    [SerializeField] private SkillChoiceRewardedReroll rerollAd;
    public GameObject thisObjectUI;
    public SkillFrame_SkillStatus_SkillSelect[] skillFrame_SkillStatus_SkillSelects;
    public TMP_Text reset_Text;
    public Button resetButton_advertise;
    public Image dimmed;

    readonly List<RandomSkillFrame> spawnedFrames = new();
    readonly List<SkillManager.RuntimeSkillSlot> activeSkillStatusSlots = new();

    StageSpawnProfile rerollProfile;
    int maxSkillChoiceRerollCount;
    int remainingSkillChoiceRerollCount;
    bool hasRerollState;
    bool choiceEventOpen;
    bool applyingCandidate;
    bool keepGamePausedOnClose;
    bool ownsGamePause;
    IDisposable pauseLease;
    bool explicitChoices;
    readonly List<TraitUpgradeCandidate> allowedChoices = new List<TraitUpgradeCandidate>(3);

    public event Action ChoiceEventClosed;
    public event Action<SkillChoiceResolution> ChoiceEventResolved;
    public event Action<TraitUpgradeCandidate> CandidateApplied;
    public event Action<RectTransform> ChoiceTargetReady;
    public bool IsChoiceEventOpen => choiceEventOpen;
    public int RerollContextVersion { get; private set; }
    public int RemainingRerolls { get { EnsureRerollState(); return remainingSkillChoiceRerollCount; } }
    public int MaxRerolls { get { EnsureRerollState(); return maxSkillChoiceRerollCount; } }
    internal GameStateManager GameState => gameStateManager;
    internal StageSpawnProfile RerollProfile { get { EnsureRerollState(); return rerollProfile; } }
    internal bool CanReroll => isActiveAndEnabled && choiceEventOpen && !explicitChoices && !applyingCandidate
        && gameStateManager != null && gameStateManager.IsPaused && !StageEntryLoading.IsVisible
        && !CombatSessionContext.SuppressLobbyPresentation && spawnedFrames.Count > 0
        && skillTraitUpgradeManager != null && randomSkillFrame_Prefab != null
        && RerollProfile != null && RemainingRerolls > 0;

    void Awake()
    {
        CacheReferences();
    }

    void OnEnable()
    {
        CacheReferences();
        LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        RegisterResetButtonListener();
        RefreshRerollUI();
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        UnregisterResetButtonListener();
        SetDimmedActive(false);
        if (choiceEventOpen)
            CancelChoiceEvent();
    }

    void OnDestroy()
    {
        CancelChoiceEvent();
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

        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>();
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

    public void Refresh()
    {
        CacheReferences();
        RefreshSkillStatusFrames();
        RefreshRerollUI();
        RefreshLocalizedFonts();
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
        BeginChoiceEvent(false);
        SetChoiceObjectActive(true);
        SetDimmedActive(true);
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

        RefreshSkillStatusFrames();
        RefreshRerollUI();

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
        GenerateChoiceFrames(false);
    }

    // A sequence keeps the same pause until its owner explicitly releases it.
    public void GenerateChoiceFrames(bool keepGamePaused)
    {
        explicitChoices = false;
        BeginChoiceEvent(keepGamePaused);
        SetChoiceObjectActive(true);
        SetDimmedActive(true);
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

        RefreshSkillStatusFrames();
        RefreshRerollUI();

        GenerateAndSpawnChoiceFrames();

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
        if (!choiceEventOpen || applyingCandidate || (rerollAd != null && rerollAd.IsBusy))
            return false;
        if (explicitChoices && !allowedChoices.Contains(candidate)) return false;

        if (skillTraitUpgradeManager == null)
        {
            Debug.LogWarning("[ChoiceSkillManager] SkillTraitUpgradeManager reference is missing.", this);
            return false;
        }

        applyingCandidate = true;
        try
        {
            bool applied = skillTraitUpgradeManager.TryApplyUpgrade(candidate);
            if (applied)
            {
                if (candidate.IsTraitUpgrade)
                    SkillDamageRuntimeCache.RecordSkillChoice(candidate.SkillId);
                CandidateApplied?.Invoke(candidate);
                CloseChoiceEvent(SkillChoiceResolution.Applied);
            }
            return applied;
        }
        finally
        {
            applyingCandidate = false;
        }
    }

    public void ResetSkillChoiceCandidates()
    {
        if (rerollAd != null) rerollAd.WatchAd();
    }

    // Only the scoped ad adapter calls this after earning the viewing (or verified ad-removal benefit).
    internal bool TryRerollAfterAd(int contextVersion, StageSpawnProfile profile)
    {
        if (RerollContextVersion != contextVersion || !CanReroll || RerollProfile != profile) return false;
        IReadOnlyList<TraitUpgradeCandidate> candidates = skillTraitUpgradeManager.GenerateUpgradeCandidates();
        if (candidates.Count == 0) return false;
        ClearFrames(false);
        RefreshSkillStatusFrames();
        SpawnChoiceFrames(candidates);
        if (spawnedFrames.Count <= 0)
        {
            CloseChoiceEvent();
            return false;
        }
        remainingSkillChoiceRerollCount--;
        RefreshRerollUI();
        RefreshLocalizedFonts();
        return true;
    }

    internal void RefreshRerollAvailability() => RefreshRerollUI();

    public void GenerateNormalRankSkillChoiceForTest()
    {
        GenerateRankSkillChoiceForTest(TraitRank.Normal);
    }

    public void GenerateRareRankSkillChoiceForTest()
    {
        GenerateRankSkillChoiceForTest(TraitRank.Rare);
    }

    public void GenerateEpicRankSkillChoiceForTest()
    {
        GenerateRankSkillChoiceForTest(TraitRank.Epic);
    }

    public void GenerateLegendRankSkillChoiceForTest()
    {
        GenerateRankSkillChoiceForTest(TraitRank.Legend);
    }

    public void ResetRerollRuntimeState()
    {
        RerollContextVersion++;
        rerollProfile = null;
        maxSkillChoiceRerollCount = 0;
        remainingSkillChoiceRerollCount = 0;
        hasRerollState = false;
        RefreshRerollUI();
    }

    void GenerateRankSkillChoiceForTest(TraitRank rank)
    {
        BeginChoiceEvent(false);
        SetChoiceObjectActive(true);
        SetDimmedActive(true);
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

        ClearFrames(false);
        RefreshSkillStatusFrames();

        IReadOnlyList<TraitUpgradeCandidate> candidates =
            skillTraitUpgradeManager.GenerateUpgradeCandidatesForRankForTest(rank);
        SpawnChoiceFrames(candidates);

        RefreshRerollUI();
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

    void GenerateAndSpawnChoiceFrames()
    {
        if (skillTraitUpgradeManager == null)
        {
            return;
        }

        IReadOnlyList<TraitUpgradeCandidate> candidates = skillTraitUpgradeManager.GenerateUpgradeCandidates();
        SpawnChoiceFrames(candidates);
    }

    void SpawnChoiceFrames(IReadOnlyList<TraitUpgradeCandidate> candidates)
    {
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

    void RefreshSkillStatusFrames()
    {
        if (skillFrame_SkillStatus_SkillSelects == null ||
            skillFrame_SkillStatus_SkillSelects.Length == 0)
        {
            return;
        }

        BuildActiveSkillStatusSlots();

        for (int index = 0; index < skillFrame_SkillStatus_SkillSelects.Length; index++)
        {
            SkillFrame_SkillStatus_SkillSelect frame = skillFrame_SkillStatus_SkillSelects[index];
            if (frame == null)
            {
                continue;
            }

            if (index >= activeSkillStatusSlots.Count)
            {
                frame.SetEmpty();
                continue;
            }

            SkillManager.RuntimeSkillSlot slot = activeSkillStatusSlots[index];
            int choiceCount = SkillDamageRuntimeCache.Instance.GetChoiceCount(slot.SkillId);
            frame.Refresh(slot.SkillDefinition, choiceCount);
        }
    }

    void BuildActiveSkillStatusSlots()
    {
        activeSkillStatusSlots.Clear();

        if (skillManager == null)
        {
            return;
        }

        foreach (SkillManager.RuntimeSkillSlot slot in skillManager.RuntimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked || !slot.IsActive)
            {
                continue;
            }

            activeSkillStatusSlots.Add(slot);
        }
    }

    void RefreshRerollUI()
    {
        EnsureRerollState();

        if (reset_Text != null)
        {
            reset_Text.text = GetLocalizedRerollText(
                remainingSkillChoiceRerollCount,
                maxSkillChoiceRerollCount);
        }

        if (resetButton_advertise != null)
        {
            resetButton_advertise.gameObject.SetActive(!explicitChoices && remainingSkillChoiceRerollCount > 0);
            resetButton_advertise.interactable = rerollAd != null && rerollAd.CanInteract;
        }
    }

    void EnsureRerollState()
    {
        StageSpawnProfile currentProfile = monsterManager != null ? monsterManager.CurrentSpawnProfile : null;
        if (hasRerollState && rerollProfile == currentProfile)
        {
            return;
        }

        rerollProfile = currentProfile;
        maxSkillChoiceRerollCount = currentProfile != null
            ? Mathf.Max(0, currentProfile.SkillChoiceRerollCount)
            : 0;
        remainingSkillChoiceRerollCount = maxSkillChoiceRerollCount;
        hasRerollState = true;
    }

    static string GetLocalizedRerollText(int remainingCount, int maxCount)
    {
        string localizedText = LocalizationSettings.StringDatabase.GetLocalizedString(
            RerollTextTable,
            RerollTextKey);

        if (string.IsNullOrEmpty(localizedText) || localizedText == RerollTextKey)
        {
            localizedText = "남은 다시 뽑기: {0}/{1}";
        }

        return string.Format(localizedText, remainingCount, maxCount);
    }

    void RegisterResetButtonListener()
    {
        if (resetButton_advertise == null)
        {
            return;
        }

        resetButton_advertise.onClick.RemoveListener(ResetSkillChoiceCandidates);
        resetButton_advertise.onClick.AddListener(ResetSkillChoiceCandidates);
    }

    void UnregisterResetButtonListener()
    {
        if (resetButton_advertise != null)
        {
            resetButton_advertise.onClick.RemoveListener(ResetSkillChoiceCandidates);
        }
    }

    void OnSelectedLocaleChanged(Locale locale)
    {
        RefreshRerollUI();
        RefreshLocalizedFonts();
    }

    [ContextMenu("Clear Frames")]
    public void ClearFrames()
    {
        CancelChoiceEvent();
    }

    void ClearFrames(bool resumeGame)
    {
        for (int index = spawnedFrames.Count - 1; index >= 0; index--)
        {
            RandomSkillFrame frame = spawnedFrames[index];
            if (frame != null)
            {
                frame.gameObject.SetActive(false);
                if (Application.isPlaying)
                    Destroy(frame.gameObject);
                else
                    DestroyImmediate(frame.gameObject);
            }
        }

        spawnedFrames.Clear();

        if (resumeGame)
        {
            CloseChoiceEvent(SkillChoiceResolution.Canceled);
        }
    }

    void BeginChoiceEvent(bool keepGamePaused)
    {
        if (choiceEventOpen)
            CancelChoiceEvent();
        RerollContextVersion++;
        choiceEventOpen = true;
        keepGamePausedOnClose = keepGamePaused;
        if (rerollAd != null) rerollAd.BindChoiceContext(this);
    }

    public void CancelChoiceEvent()
    {
        if (choiceEventOpen)
            CloseChoiceEvent(SkillChoiceResolution.Canceled);
        else
            ResumeAfterChoiceSequence();
    }

    public void ResumeAfterChoiceSequence()
    {
        if (!ownsGamePause)
            return;
        ownsGamePause = false;
        ResumeGame();
    }

    void CloseChoiceEvent(SkillChoiceResolution resolution = SkillChoiceResolution.Unavailable)
    {
        if (!choiceEventOpen)
            return;

        choiceEventOpen = false;
        RerollContextVersion++;
        bool releasePause = !keepGamePausedOnClose || resolution != SkillChoiceResolution.Applied;
        keepGamePausedOnClose = false;
        ClearFrames(false);
        SetDimmedActive(false);

        if (deactivateWhenClosed)
        {
            SetChoiceObjectActive(false);
        }

        if (releasePause)
            ResumeAfterChoiceSequence();

        try
        {
            ChoiceEventClosed?.Invoke();
        }
        finally
        {
            ChoiceEventResolved?.Invoke(resolution);
        }
    }

    void SetChoiceObjectActive(bool isActive)
    {
        GameObject targetObject = thisObjectUI != null ? thisObjectUI : gameObject;
        if (targetObject.activeSelf != isActive)
        {
            targetObject.SetActive(isActive);
        }
    }

    void SetDimmedActive(bool isActive)
    {
        if (dimmed != null && dimmed.gameObject.activeSelf != isActive)
        {
            dimmed.gameObject.SetActive(isActive);
        }
    }

    void PauseGame()
    {
        if (gameStateManager != null)
        {
            if (pauseLease == null) pauseLease = gameStateManager.AcquirePause();
            ownsGamePause = true;
        }
        else
        {
            if (Time.timeScale > 0f)
                ownsGamePause = true;
            Time.timeScale = 0f;
        }
        RefreshRerollUI();
        if (rerollAd != null) rerollAd.PrepareAd();
    }

    void ResumeGame()
    {
        if (pauseLease != null)
        { var lease = pauseLease; pauseLease = null; lease.Dispose(); return; }
        if (gameStateManager != null)
        {
            // A result, reset, or lobby transition may already have replaced the pause.
            if (gameStateManager.IsPaused)
                gameStateManager.ResumeGame();
        }
        else
        {
            Time.timeScale = 1f;
        }
    }

    public bool OpenChoice(IReadOnlyList<TraitUpgradeCandidate> candidates)
    {
        CacheReferences();
        if (choiceEventOpen || candidates == null || candidates.Count < 1 || candidates.Count > 3
            || skillTraitUpgradeManager == null || randomSkillFrame_Prefab == null) return false;
        var valid = skillTraitUpgradeManager.BuildAvailableUpgradeCandidates();
        allowedChoices.Clear();
        foreach (var candidate in candidates)
        {
            bool found = false;
            foreach (var available in valid) if (available.Equals(candidate)) { found = true; break; }
            if (!found || allowedChoices.Contains(candidate)
                || !skillTraitUpgradeManager.TryGetCandidatePresentation(candidate, out _)) return false;
            allowedChoices.Add(candidate);
        }
        BeginChoiceEvent(false);
        explicitChoices = true;
        SetChoiceObjectActive(true); SetDimmedActive(true);
        ClearFrames(false);
        RefreshSkillStatusFrames(); RefreshRerollUI();
        SpawnChoiceFrames(allowedChoices);
        RefreshLocalizedFonts();
        if (spawnedFrames.Count != allowedChoices.Count) { CloseChoiceEvent(); return false; }
        PauseGame();
        ChoiceTargetReady?.Invoke(spawnedFrames[0].transform as RectTransform);
        return true;
    }
}
