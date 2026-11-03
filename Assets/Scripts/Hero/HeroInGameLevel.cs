using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HeroInGameLevel : MonoBehaviour
{
    const int MinLevel = 1;
    const int MaxDisplayLevel = 20;
    const int MaxInternalLevel = MaxDisplayLevel + MinLevel;
    const float DefaultMaxExp = 100f;

    static HeroInGameLevel instance;

    public Slider ingameLevelSlider;
    public int nowLevel = MinLevel;
    public float nowExp;
    public float maxExp = DefaultMaxExp;

    [SerializeField] private ChoiceSkillManager choiceSkillManager;
    [SerializeField] private bool triggerChoiceEventOnLevelUp = true;
    [SerializeField] private TextAsset requiredExpByLevelCsv;
    [SerializeField] private float[] requiredExpByLevel =
    {
        30f, 60f, 80f, 105f, 130f,
        155f, 185f, 215f, 245f, 275f,
        305f, 335f, 365f, 395f, 425f,
        455f, 485f, 515f, 545f, 585f
    };
    public TMP_Text nowLevelText;

    private bool isWaitingForLevelUpChoice;
    private readonly List<Coroutine> delayedExpCoroutines = new();
    bool bossProgressionEnabled;
    bool bossProgressionBlocked;
    bool bossChoiceConsumesExp;
    bool resolvingBossChoice;
    double bossExp;
    float bossChoiceExpCost;
    int pendingStartingLevelUps;
    int bossProgressionVersion;
    ChoiceSkillManager bossChoiceOwner;
    TaskCompletionSource<bool> startingLevelUpsCompletion;
    CancellationToken startingLevelUpsCancellation;
    CancellationTokenRegistration startingLevelUpsCancellationRegistration;

    public event Action<int> LevelUp;
    public event Action PresentationChanged;
    Func<bool> tutorialChoiceOpener;

    public void ConfigureTutorialChoices(Func<bool> opener)
    {
        UnsubscribeChoiceEvent();
        isWaitingForLevelUpChoice = false;
        tutorialChoiceOpener = opener;
    }

    public void RestoreTutorialProgress(int level, int experience)
    {
        if (level < 1 || level > 4 || experience < 0 || isWaitingForLevelUpChoice)
            throw new ArgumentOutOfRangeException(nameof(level));
        nowLevel = level;
        maxExp = GetRequiredExpForNextLevel();
        if (experience >= maxExp) throw new ArgumentOutOfRangeException(nameof(experience));
        nowExp = experience;
        RefreshPresentation();
    }

    public int CurrentLevel => nowLevel;
    public int CurrentDisplayLevel => Mathf.Clamp(nowLevel - MinLevel, 0, MaxDisplayLevel);
    public int MaxDisplayLevelValue => MaxDisplayLevel;
    public float CurrentExp => nowExp;
    public float RequiredExpForCurrentLevel => maxExp;
    public float ExpProgress01 => IsMaxLevel() ? 1f : maxExp > 0f ? Mathf.Clamp01(nowExp / maxExp) : 0f;
    public bool IsWaitingForLevelUpChoice => isWaitingForLevelUpChoice;
    public bool IsBossProgressionEnabled => bossProgressionEnabled;

    private void Awake()
    {
        instance = this;
        CacheReferences();
        LoadRequiredExpByLevelCsv();
        ResetRuntimeState();
    }

    private void OnEnable()
    {
        instance = this;
        CacheReferences();
        RefreshPresentation();
    }

    private void OnDestroy()
    {
        ConfigureBossProgression(false);
        StopDelayedExpRewards();
        UnsubscribeChoiceEvent();

        if (instance == this)
        {
            instance = null;
        }
    }

    private void OnDisable()
    {
        if (bossProgressionEnabled)
            ConfigureBossProgression(false);
    }

    private void Update()
    {
        ProcessBossProgression();
    }

    private void OnValidate()
    {
        nowLevel = Mathf.Clamp(nowLevel, MinLevel, MaxInternalLevel);
        nowExp = Mathf.Max(0f, nowExp);
        LoadRequiredExpByLevelCsv();
        ValidateRequiredExpTable();
        maxExp = GetRequiredExpForNextLevel();
        RefreshPresentation();
    }

    public static void AddExpToCurrentHero(float exp)
    {
        HeroInGameLevel target = GetOrCreateInstance();
        target.AddExp(exp);
    }

    public static void AddExpToCurrentHero(float exp, float delaySeconds)
    {
        HeroInGameLevel target = GetOrCreateInstance();
        target.AddExp(exp, delaySeconds);
    }

    public void AddExp(float exp)
    {
        if (bossProgressionEnabled)
        {
            AddBossExperience(exp);
            return;
        }

        if (exp <= 0f || IsMaxLevel())
        {
            RefreshPresentation();
            return;
        }

        if (isWaitingForLevelUpChoice)
        {
            return;
        }

        nowExp += exp;

        if (nowExp >= maxExp)
        {
            nowExp = maxExp;
            RefreshPresentation();
            BeginLevelUpChoice();
            return;
        }

        RefreshPresentation();
    }

    public void AddExp(float exp, float delaySeconds)
    {
        if (delaySeconds <= 0f)
        {
            AddExp(exp);
            return;
        }

        Coroutine delayedExpCoroutine = null;
        delayedExpCoroutine = StartCoroutine(AddExpAfterDelay(exp, delaySeconds, () =>
        {
            delayedExpCoroutines.Remove(delayedExpCoroutine);
        }));
        delayedExpCoroutines.Add(delayedExpCoroutine);
    }

    public void ResetRuntimeState()
    {
        tutorialChoiceOpener = null;
        ConfigureBossProgression(false);
        StopDelayedExpRewards();
        LoadRequiredExpByLevelCsv();
        nowLevel = MinLevel;
        nowExp = 0f;
        maxExp = GetRequiredExpForNextLevel();
        isWaitingForLevelUpChoice = false;
        UnsubscribeChoiceEvent();
        RefreshPresentation();
    }

    public void ConfigureBossProgression(bool enabled)
    {
        if (bossProgressionEnabled == enabled && enabled)
            return;

        bossProgressionVersion++;
        bool ownedChoice = bossChoiceOwner != null;
        ChoiceSkillManager owner = bossChoiceOwner;
        if (owner != null)
            owner.ChoiceEventResolved -= HandleBossChoiceResolved;
        bossChoiceOwner = null;
        bossProgressionEnabled = false;
        bossProgressionBlocked = false;
        pendingStartingLevelUps = 0;
        bossExp = 0d;
        bossChoiceConsumesExp = false;
        bossChoiceExpCost = 0f;
        if (ownedChoice)
        {
            isWaitingForLevelUpChoice = false;
            owner.CancelChoiceEvent();
        }
        CompleteStartingLevelUps(false);

        if (enabled)
        {
            UnsubscribeChoiceEvent();
            isWaitingForLevelUpChoice = false;
            bossProgressionEnabled = true;
            bossExp = Math.Max(0d, nowExp);
        }
    }

    public Task<bool> GrantStartingLevelUpsAsync(int count, CancellationToken cancellationToken)
    {
        if (!bossProgressionEnabled || count < 0 || count > MaxInternalLevel - nowLevel
            || startingLevelUpsCompletion != null || isWaitingForLevelUpChoice
            || cancellationToken.IsCancellationRequested)
            return Task.FromResult(false);
        if (count == 0)
            return Task.FromResult(true);

        pendingStartingLevelUps = count;
        bossProgressionBlocked = false;
        startingLevelUpsCancellation = cancellationToken;
        startingLevelUpsCompletion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> result = startingLevelUpsCompletion.Task;
        int version = ++bossProgressionVersion;
        int ownerThread = Thread.CurrentThread.ManagedThreadId;
        SynchronizationContext ownerContext = SynchronizationContext.Current;
        CancellationTokenRegistration registration = cancellationToken.Register(() =>
        {
            // Unity objects must only be touched from the caller's Unity thread.
            if (Thread.CurrentThread.ManagedThreadId == ownerThread)
                CancelStartingLevelUps(version);
            else
                ownerContext?.Post(_ => CancelStartingLevelUps(version), null);
        });
        if (startingLevelUpsCompletion != null && version == bossProgressionVersion)
            startingLevelUpsCancellationRegistration = registration;
        else
            registration.Dispose();
        // A token canceled from another thread is also observed by Update.
        ProcessBossProgression();
        return result;
    }

    public void AddBossExperience(double exp)
    {
        if (!bossProgressionEnabled || exp <= 0d || double.IsNaN(exp) || double.IsInfinity(exp) || IsMaxLevel())
            return;
        bossExp += exp;
        bossProgressionBlocked = false;
        RefreshBossExp();
        ProcessBossProgression();
    }

    void ProcessBossProgression()
    {
        if (!bossProgressionEnabled)
            return;
        if (startingLevelUpsCompletion != null && startingLevelUpsCancellation.IsCancellationRequested)
        {
            CancelStartingLevelUps(bossProgressionVersion);
            return;
        }
        if (isWaitingForLevelUpChoice || bossProgressionBlocked || resolvingBossChoice)
            return;
        if (IsMaxLevel())
        {
            ReleaseBossChoicePause();
            return;
        }
        if (pendingStartingLevelUps == 0 && bossExp < maxExp)
        {
            ReleaseBossChoicePause();
            return;
        }

        CacheReferences();
        if (choiceSkillManager == null)
        {
            Debug.LogWarning("[HeroInGameLevel] Boss progression requires a skill choice manager.", this);
            bossProgressionBlocked = true;
            pendingStartingLevelUps = 0;
            CompleteStartingLevelUps(false);
            return;
        }

        bossChoiceConsumesExp = pendingStartingLevelUps == 0;
        bossChoiceExpCost = maxExp;
        bossChoiceOwner = choiceSkillManager;
        isWaitingForLevelUpChoice = true;
        bossChoiceOwner.ChoiceEventResolved -= HandleBossChoiceResolved;
        bossChoiceOwner.ChoiceEventResolved += HandleBossChoiceResolved;
        try
        {
            bossChoiceOwner.GenerateChoiceFrames(true);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[HeroInGameLevel] Boss skill choice failed: " + exception.Message, this);
            HandleBossChoiceResolved(SkillChoiceResolution.Unavailable);
        }
    }

    void HandleBossChoiceResolved(SkillChoiceResolution resolution)
    {
        if (!bossProgressionEnabled || !isWaitingForLevelUpChoice)
            return;
        resolvingBossChoice = true;
        try
        {
            ResolveBossChoice(resolution);
        }
        finally
        {
            resolvingBossChoice = false;
        }
    }

    void ResolveBossChoice(SkillChoiceResolution resolution)
    {
        int version = bossProgressionVersion;
        if (bossChoiceOwner != null)
            bossChoiceOwner.ChoiceEventResolved -= HandleBossChoiceResolved;
        isWaitingForLevelUpChoice = false;

        if (resolution != SkillChoiceResolution.Applied)
        {
            bossProgressionBlocked = true;
            pendingStartingLevelUps = 0;
            ReleaseBossChoicePause();
            CompleteStartingLevelUps(false);
            return;
        }

        if (bossChoiceConsumesExp)
            bossExp = Math.Max(0d, bossExp - bossChoiceExpCost);
        else
            pendingStartingLevelUps--;
        nowLevel = Mathf.Min(nowLevel + 1, MaxInternalLevel);
        maxExp = GetRequiredExpForNextLevel();
        if (IsMaxLevel())
            bossExp = 0d;
        RefreshBossExp();

        if (version != bossProgressionVersion || !bossProgressionEnabled)
            return;
        LevelUp?.Invoke(nowLevel);
        if (version != bossProgressionVersion || !bossProgressionEnabled)
            return;

        if (pendingStartingLevelUps == 0 && startingLevelUpsCompletion != null)
        {
            ReleaseBossChoicePause();
            CompleteStartingLevelUps(true);
        }
        else if (IsMaxLevel() || (pendingStartingLevelUps == 0 && bossExp < maxExp))
            ReleaseBossChoicePause();
        // Open the next choice from Update, after the old UI has fully closed.
    }

    void RefreshBossExp()
    {
        nowExp = IsMaxLevel() ? maxExp : (float)bossExp;
        RefreshPresentation();
    }

    void ReleaseBossChoicePause()
    {
        ChoiceSkillManager owner = bossChoiceOwner;
        bossChoiceOwner = null;
        if (owner != null)
        {
            owner.ChoiceEventResolved -= HandleBossChoiceResolved;
            owner.CancelChoiceEvent();
        }
    }

    void CancelStartingLevelUps(int version)
    {
        if (version != bossProgressionVersion || startingLevelUpsCompletion == null)
            return;
        pendingStartingLevelUps = 0;
        bossProgressionBlocked = true;
        isWaitingForLevelUpChoice = false;
        ReleaseBossChoicePause();
        CompleteStartingLevelUps(false);
    }

    void CompleteStartingLevelUps(bool success)
    {
        TaskCompletionSource<bool> completion = startingLevelUpsCompletion;
        startingLevelUpsCompletion = null;
        startingLevelUpsCancellationRegistration.Dispose();
        startingLevelUpsCancellationRegistration = default;
        startingLevelUpsCancellation = default;
        completion?.TrySetResult(success);
    }

    private void BeginLevelUpChoice()
    {
        if (IsMaxLevel())
        {
            nowExp = maxExp;
            return;
        }

        if (!triggerChoiceEventOnLevelUp)
        {
            CompletePendingLevelUp();
            return;
        }

        isWaitingForLevelUpChoice = true;
        TriggerChoiceEvent();
    }

    private void CompletePendingLevelUp()
    {
        UnsubscribeChoiceEvent();

        if (!isWaitingForLevelUpChoice && triggerChoiceEventOnLevelUp)
        {
            return;
        }

        isWaitingForLevelUpChoice = false;
        nowLevel = Mathf.Min(nowLevel + 1, MaxInternalLevel);

        if (IsMaxLevel())
        {
            nowExp = maxExp;
        }
        else
        {
            maxExp = GetRequiredExpForNextLevel();
            nowExp = 0f;
        }

        LevelUp?.Invoke(nowLevel);
        RefreshPresentation();
    }

    private void TriggerChoiceEvent()
    {
        CacheReferences();

        if (choiceSkillManager == null)
        {
            Debug.LogWarning("[HeroInGameLevel] ChoiceSkillManager reference is missing.", this);
            CompletePendingLevelUp();
            return;
        }

        if (tutorialChoiceOpener != null)
        {
            choiceSkillManager.ChoiceEventResolved -= HandleTutorialChoiceResolved;
            choiceSkillManager.ChoiceEventResolved += HandleTutorialChoiceResolved;
            if (!tutorialChoiceOpener())
            {
                UnsubscribeChoiceEvent();
                isWaitingForLevelUpChoice = false;
                throw new InvalidOperationException("Tutorial candidates are unavailable.");
            }
            return;
        }

        choiceSkillManager.ChoiceEventClosed -= CompletePendingLevelUp;
        choiceSkillManager.ChoiceEventClosed += CompletePendingLevelUp;
        choiceSkillManager.GenerateChoiceFrames();
    }

    private void UnsubscribeChoiceEvent()
    {
        if (choiceSkillManager != null)
        {
            choiceSkillManager.ChoiceEventClosed -= CompletePendingLevelUp;
            choiceSkillManager.ChoiceEventResolved -= HandleTutorialChoiceResolved;
        }
    }

    void HandleTutorialChoiceResolved(SkillChoiceResolution resolution)
    {
        if (resolution == SkillChoiceResolution.Applied) CompletePendingLevelUp();
        else { UnsubscribeChoiceEvent(); isWaitingForLevelUpChoice = false; }
    }

    private IEnumerator AddExpAfterDelay(float exp, float delaySeconds, Action completed)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, delaySeconds));
        AddExp(exp);
        completed?.Invoke();
    }

    private void StopDelayedExpRewards()
    {
        foreach (Coroutine delayedExpCoroutine in delayedExpCoroutines)
        {
            if (delayedExpCoroutine != null)
            {
                StopCoroutine(delayedExpCoroutine);
            }
        }

        delayedExpCoroutines.Clear();
    }

    private void RefreshPresentation()
    {
        RefreshSlider();
        RefreshLevelText();
        PresentationChanged?.Invoke();
    }

    private void RefreshSlider()
    {
        if (ingameLevelSlider == null)
        {
            return;
        }

        ingameLevelSlider.minValue = 0f;
        ingameLevelSlider.maxValue = 1f;
        ingameLevelSlider.value = ExpProgress01;
    }

    private float GetRequiredExpForNextLevel()
    {
        if (requiredExpByLevel == null || requiredExpByLevel.Length == 0)
        {
            return DefaultMaxExp;
        }

        int tableIndex = Mathf.Clamp(nowLevel - MinLevel, 0, requiredExpByLevel.Length - 1);
        return Mathf.Max(1f, requiredExpByLevel[tableIndex]);
    }

    private void ValidateRequiredExpTable()
    {
        if (requiredExpByLevel == null || requiredExpByLevel.Length == 0)
        {
            requiredExpByLevel = new[] { DefaultMaxExp };
            return;
        }

        for (int index = 0; index < requiredExpByLevel.Length; index++)
        {
            requiredExpByLevel[index] = Mathf.Max(1f, requiredExpByLevel[index]);
        }
    }

    private void LoadRequiredExpByLevelCsv()
    {
        if (requiredExpByLevelCsv == null)
        {
            ValidateRequiredExpTable();
            return;
        }

        if (!TryParseRequiredExpByLevelCsv(requiredExpByLevelCsv.text, out float[] parsedExpTable))
        {
            Debug.LogWarning($"[HeroInGameLevel] Failed to parse required EXP CSV: {requiredExpByLevelCsv.name}", this);
            ValidateRequiredExpTable();
            return;
        }

        requiredExpByLevel = parsedExpTable;
        ValidateRequiredExpTable();
    }

    private static bool TryParseRequiredExpByLevelCsv(string csvText, out float[] parsedExpTable)
    {
        parsedExpTable = null;
        if (string.IsNullOrWhiteSpace(csvText))
        {
            return false;
        }

        List<float> requiredExpValues = new();
        string[] lines = csvText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            string[] columns = line.Split(',');
            if (columns.Length == 0)
            {
                continue;
            }

            string firstColumn = columns[0].Trim().Trim('\uFEFF');
            if (firstColumn.Equals("level", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string expColumn = columns.Length >= 2 ? columns[1].Trim() : firstColumn;
            if (!float.TryParse(
                    expColumn,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float requiredExp))
            {
                return false;
            }

            requiredExpValues.Add(Mathf.Max(1f, requiredExp));
        }

        if (requiredExpValues.Count == 0)
        {
            return false;
        }

        parsedExpTable = requiredExpValues.ToArray();
        return true;
    }

    private void RefreshLevelText()
    {
        if (nowLevelText == null)
        {
            return;
        }

        nowLevelText.text = $"Lv{CurrentDisplayLevel} / Lv{MaxDisplayLevel}";
    }
    private bool IsMaxLevel()
    {
        return nowLevel >= MaxInternalLevel;
    }

    private void CacheReferences()
    {
        if (ingameLevelSlider == null)
        {
            ingameLevelSlider = GetComponentInChildren<Slider>(true);
        }

        if (choiceSkillManager == null)
        {
            choiceSkillManager = FindSceneObjectOfType<ChoiceSkillManager>();
        }
    }

    private static HeroInGameLevel GetOrCreateInstance()
    {
        if (instance != null)
        {
            return instance;
        }

        instance = FindSceneObjectOfType<HeroInGameLevel>();
        if (instance != null)
        {
            return instance;
        }

        GameObject levelObject = new GameObject(nameof(HeroInGameLevel));
        instance = levelObject.AddComponent<HeroInGameLevel>();
        return instance;
    }

    private static T FindSceneObjectOfType<T>() where T : MonoBehaviour
    {
        T activeObject = FindFirstObjectByType<T>();
        if (activeObject != null)
        {
            return activeObject;
        }

        T[] objects = Resources.FindObjectsOfTypeAll<T>();
        foreach (T target in objects)
        {
            if (target != null && target.gameObject.scene.IsValid())
            {
                return target;
            }
        }

        return null;
    }
}
