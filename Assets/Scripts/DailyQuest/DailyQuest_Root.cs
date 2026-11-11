using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DailyQuest_Root : MonoBehaviour
{
    private const string DefaultStateKey = "project_s.daily_quests.state";
    private const float PlayTimeSaveIntervalSeconds = 5f;

    private static DailyQuest_Root instance;

    [Header("Header")]
    public TMP_Text title;
    public TMP_Text endsIn_time;
    public Slider completeAllOfTheDailyQuests_Slider;

    [Header("Daily Quest")]
    [SerializeField] private DailyQuestCatalogSO questCatalog;
    [SerializeField] private DailyQuest_ListFrame rowPrefab;
    [SerializeField, Min(1)] private int questsPerDay = DailyQuestCatalogSO.DailyQuestCount;
    [SerializeField] private string stateKey = DefaultStateKey;

    private readonly List<DailyQuest_ListFrame> rowFrames = new();
    private IDailyQuestStateStore stateStore;
    private PlayerPrefsDailyQuestClaimCountOutbox claimCountOutbox;
    private DailyQuestStateData currentState;
    private ResultRewardGrantService rewardGrantService;
    private LocalizedFontManager localizedFontManager;
    private TMP_Text allQuestsProgressText;
    private Transform questListContent;
    private Button allQuestsRewardButton;
    private float pendingPlayTimeSaveSeconds;
    private float nextRefreshTime;
    private float nextClaimCountRetryTime;
    private bool isFlushingClaimCountOutbox;
    private bool hasWarnedMissingRows;
    private bool hasUnsavedChanges;

    public static DailyQuest_Root Instance => instance;

    public void PrepareRewardNotifications()
    {
        EnsureInfrastructure();
        EnsureStateForToday();
    }

    public int AvailableRewardCount
    {
        get
        {
            if (currentState?.selectedQuestIds == null || questCatalog == null) return 0;
            int count = 0;
            foreach (string id in currentState.selectedQuestIds)
            {
                var quest = questCatalog.FindById(id);
                var progress = FindProgress(currentState, id);
                if (quest != null && progress != null && !progress.claimed && quest.HasReward
                    && progress.progress >= quest.TargetCount
                    && RewardAvailability.CanReceive(quest.RewardItem, quest.RewardCount)) count++;
            }
            return count + (CanClaimCompletionReward ? 1 : 0);
        }
    }

    public bool CanClaimCompletionReward
    {
        get
        {
            if (currentState?.selectedQuestIds == null || questCatalog == null
                || currentState.allQuestsRewardClaimed || !questCatalog.HasAllQuestsReward
                || currentState.selectedQuestIds.Length != Mathf.Max(1, questsPerDay)) return false;
            foreach (string id in currentState.selectedQuestIds)
            {
                var quest = questCatalog.FindById(id);
                var progress = FindProgress(currentState, id);
                if (quest == null || progress == null || progress.progress < quest.TargetCount) return false;
            }
            return RewardAvailability.CanReceive(questCatalog.AllQuestsRewardItem, questCatalog.AllQuestsRewardCount);
        }
    }

    public static void ReportProgress(DailyQuestObjectiveType objectiveType, float amount = 1f)
    {
        if (instance == null)
        {
            instance = FindFirstObjectByType<DailyQuest_Root>(FindObjectsInactive.Include);
        }

        if (instance != null)
        {
            instance.EnsureInfrastructure();
            instance.AddProgress(objectiveType, amount);
        }
    }

    // The quest panel can stay inactive throughout combat. Stage/app lifecycle
    // owners flush the existing receiver without activating or searching for UI.
    public static void FlushPendingProgress()
    {
        if (instance != null)
        {
            instance.SaveCurrentState();
        }
    }

    private void Awake()
    {
        if (instance == null || instance == this)
        {
            instance = this;
        }
        else
        {
            Debug.LogWarning("[DailyQuest_Root] Multiple daily quest roots are active. The first root remains the progress receiver.", this);
        }

        EnsureInfrastructure();
        CacheQuestListContent();
        EnsureStateForToday();
    }

    private void OnEnable()
    {
        EnsureInfrastructure();

        CacheQuestListContent();
        EnsureStateForToday();
        RenderCurrentState();
        RevealFirstReward();
        RefreshResetTime();
        TryFlushClaimCountOutbox();
        nextRefreshTime = Time.unscaledTime + 1f;
    }

    void RevealFirstReward()
    {
        ScrollRect scroll = GetComponentInChildren<ScrollRect>();
        foreach (DailyQuest_ListFrame row in rowFrames)
            if (row != null && row.CanClaimReward)
            {
                RewardScrollFocus.Reveal(scroll, row.transform as RectTransform);
                return;
            }
        if (CanClaimCompletionReward && allQuestsRewardButton != null)
            RewardScrollFocus.Reveal(scroll, allQuestsRewardButton.transform as RectTransform);
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefreshTime)
        {
            return;
        }

        nextRefreshTime = Time.unscaledTime + 1f;
        string previousDayKey = currentState != null ? currentState.dayKey : null;
        EnsureStateForToday();
        if (currentState != null
            && !string.Equals(previousDayKey, currentState.dayKey, StringComparison.Ordinal))
        {
            RenderCurrentState();
        }

        RefreshResetTime();
        TryFlushClaimCountOutbox();
    }

    private void OnDisable()
    {
        SaveCurrentState();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            SaveCurrentState();
        }
    }

    private void OnApplicationQuit()
    {
        SaveCurrentState();
    }

    private void OnDestroy()
    {
        SaveCurrentState();
        if (allQuestsRewardButton != null)
        {
            allQuestsRewardButton.onClick.RemoveListener(HandleAllQuestsRewardClaim);
        }

        if (instance == this)
        {
            instance = null;
        }
    }

    private void AddProgress(DailyQuestObjectiveType objectiveType, float amount)
    {
        if (amount <= 0f || questCatalog == null)
        {
            return;
        }

        EnsureStateForToday();
        if (currentState == null)
        {
            return;
        }

        bool changed = false;
        bool shouldRender = objectiveType != DailyQuestObjectiveType.PlayTimeSeconds;
        bool completedQuest = false;
        for (int index = 0; index < currentState.selectedQuestIds.Length; index++)
        {
            DailyQuestDefinition quest = questCatalog.FindById(currentState.selectedQuestIds[index]);
            if (quest == null || quest.ObjectiveType != objectiveType)
            {
                continue;
            }

            DailyQuestProgressData progress = FindProgress(currentState, quest.QuestId);
            if (progress == null || progress.progress >= quest.TargetCount)
            {
                continue;
            }

            float previousProgress = progress.progress;
            progress.progress = Mathf.Min(quest.TargetCount, progress.progress + amount);
            if (Mathf.Approximately(previousProgress, progress.progress))
            {
                continue;
            }

            changed = true;
            bool completedNow = progress.progress >= quest.TargetCount;
            completedQuest |= completedNow;
            shouldRender |= completedNow
                || objectiveType == DailyQuestObjectiveType.PlayTimeSeconds
                && Mathf.FloorToInt(previousProgress) != Mathf.FloorToInt(progress.progress);
        }

        if (!changed)
        {
            return;
        }

        hasUnsavedChanges = true;
        if (objectiveType == DailyQuestObjectiveType.PlayTimeSeconds)
        {
            pendingPlayTimeSaveSeconds += amount;
            if (pendingPlayTimeSaveSeconds >= PlayTimeSaveIntervalSeconds || completedQuest)
            {
                SaveCurrentState();
            }
        }
        else if (objectiveType != DailyQuestObjectiveType.NormalMonsterKills
            && objectiveType != DailyQuestObjectiveType.EliteKills
            && objectiveType != DailyQuestObjectiveType.BossKills)
        {
            SaveCurrentState();
        }

        // Kill progress, including completion, stays in memory until a stage/app
        // boundary or an existing play-time/reward save flushes the shared state.

        if (completedQuest) RewardNotificationService.Invalidate();
        if (isActiveAndEnabled && shouldRender)
        {
            RenderCurrentState();
        }
    }

    private void EnsureInfrastructure()
    {
        stateStore ??= new PlayerPrefsDailyQuestStateStore(stateKey);
        claimCountOutbox ??= new PlayerPrefsDailyQuestClaimCountOutbox();
    }

    private void EnsureStateForToday()
    {
        if (questCatalog == null)
        {
            return;
        }

        string todayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        if (currentState != null && string.Equals(currentState.dayKey, todayKey, StringComparison.Ordinal))
        {
            return;
        }

        DailyQuestStateData savedState = stateStore != null ? stateStore.Load() : null;
        if (IsUsableState(savedState, todayKey))
        {
            currentState = savedState;
            EnsureProgressEntries(currentState);
            hasUnsavedChanges = true;
            return;
        }

        currentState = CreateNewState(todayKey);
        hasUnsavedChanges = true;
        RewardNotificationService.Invalidate();
        SaveCurrentState();
    }

    private bool IsUsableState(DailyQuestStateData state, string todayKey)
    {
        if (state == null
            || state.schemaVersion != 1
            || !string.Equals(state.dayKey, todayKey, StringComparison.Ordinal)
            || state.selectedQuestIds == null
            || state.selectedQuestIds.Length == 0)
        {
            return false;
        }

        HashSet<string> selectedIds = new(StringComparer.Ordinal);
        for (int index = 0; index < state.selectedQuestIds.Length; index++)
        {
            string questId = state.selectedQuestIds[index];
            if (string.IsNullOrWhiteSpace(questId)
                || !selectedIds.Add(questId)
                || questCatalog.FindById(questId) == null)
            {
                return false;
            }
        }

        int expectedCount = Mathf.Min(Mathf.Max(1, questsPerDay), CountValidQuests());
        return state.selectedQuestIds.Length == expectedCount;
    }

    private int CountValidQuests()
    {
        int count = 0;
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (DailyQuestDefinition quest in questCatalog.Quests)
        {
            if (quest != null && quest.IsValid && ids.Add(quest.QuestId))
            {
                count++;
            }
        }

        return count;
    }

    private DailyQuestStateData CreateNewState(string dayKey)
    {
        int seed = Guid.NewGuid().GetHashCode();
        List<DailyQuestDefinition> selectedQuests = questCatalog.SelectRandomQuests(questsPerDay, seed);
        string[] selectedIds = new string[selectedQuests.Count];
        DailyQuestProgressData[] progressEntries = new DailyQuestProgressData[selectedQuests.Count];

        for (int index = 0; index < selectedQuests.Count; index++)
        {
            string questId = selectedQuests[index].QuestId;
            selectedIds[index] = questId;
            progressEntries[index] = new DailyQuestProgressData { questId = questId, progress = 0f };
        }

        if (selectedQuests.Count != questsPerDay)
        {
            Debug.LogWarning(
                $"[DailyQuest_Root] The catalog contains {selectedQuests.Count} valid quest(s); {questsPerDay} are configured per day.",
                this);
        }

        return new DailyQuestStateData
        {
            schemaVersion = 1,
            dayKey = dayKey,
            selectedQuestIds = selectedIds,
            questProgress = progressEntries
        };
    }

    private void EnsureProgressEntries(DailyQuestStateData state)
    {
        List<DailyQuestProgressData> normalized = new();
        for (int index = 0; index < state.selectedQuestIds.Length; index++)
        {
            string questId = state.selectedQuestIds[index];
            DailyQuestProgressData existing = FindProgress(state, questId);
            normalized.Add(new DailyQuestProgressData
            {
                questId = questId,
                progress = Mathf.Clamp(existing != null ? existing.progress : 0f, 0f, questCatalog.FindById(questId).TargetCount),
                claimed = existing != null && existing.claimed
            });
        }

        state.questProgress = normalized.ToArray();
    }

    private void SaveCurrentState()
    {
        if (!hasUnsavedChanges || stateStore == null || currentState == null
            || PlayerAccountReset.IsBlocking)
        {
            return;
        }

        stateStore.Save(currentState);
        hasUnsavedChanges = false;
        pendingPlayTimeSaveSeconds = 0f;
    }

    private void CacheQuestListContent()
    {
        if (questListContent != null)
        {
            return;
        }

        ScrollRect scrollRect = GetComponentInChildren<ScrollRect>(true);
        questListContent = scrollRect != null ? scrollRect.content : null;
    }

    private void RenderCurrentState()
    {
        if (questCatalog == null || currentState == null)
        {
            return;
        }

        CacheQuestListContent();
        CacheAndPrepareRows();
        if (rowFrames.Count == 0)
        {
            if (!hasWarnedMissingRows)
            {
                Debug.LogWarning("[DailyQuest_Root] No DailyQuest_ListFrame row prefab was found under the scroll content.", this);
                hasWarnedMissingRows = true;
            }

            return;
        }

        for (int index = 0; index < currentState.selectedQuestIds.Length; index++)
        {
            DailyQuestDefinition quest = questCatalog.FindById(currentState.selectedQuestIds[index]);
            if (quest == null)
            {
                continue;
            }

            DailyQuestProgressData progress = FindProgress(currentState, quest.QuestId);
            DailyQuest_ListFrame row = rowFrames[index];
            row.gameObject.SetActive(true);
            row.ClaimRequested -= HandleClaimRequested;
            row.ClaimRequested += HandleClaimRequested;
            row.NavigateRequested -= HandleNavigateRequested;
            row.NavigateRequested += HandleNavigateRequested;
            row.Bind(
                quest,
                progress != null ? progress.progress : 0f,
                progress != null && progress.claimed);
            ApplyLocalizedFonts(row.transform);
        }

        for (int index = currentState.selectedQuestIds.Length; index < rowFrames.Count; index++)
        {
            rowFrames[index].gameObject.SetActive(false);
        }

        RefreshTotalProgress();
    }

    private void ApplyLocalizedFonts(Transform root)
    {
        if (root == null)
        {
            return;
        }

        localizedFontManager ??= GetComponentInParent<LocalizedFontManager>();
        localizedFontManager ??= FindFirstObjectByType<LocalizedFontManager>();
        localizedFontManager?.ApplyFonts(root);
    }

    private void HandleNavigateRequested(string questId)
    {
        DailyQuestDefinition quest = questCatalog != null ? questCatalog.FindById(questId) : null;
        if (quest == null)
        {
            return;
        }

        if (quest.ButtonDestination != DailyQuestButtonDestination.StageSelect)
        {
            Debug.LogWarning($"[DailyQuest_Root] Unsupported button destination for quest '{questId}'.", this);
            return;
        }

        StageManager stageManager = FindFirstObjectByType<StageManager>(FindObjectsInactive.Include);
        if (stageManager == null)
        {
            Debug.LogWarning("[DailyQuest_Root] StageManager was not found; the stage selection screen could not be opened.", this);
            return;
        }

        stageManager.StageButton();
        gameObject.SetActive(false);
    }

    private void HandleClaimRequested(string questId)
    {
        EnsureStateForToday();
        if (currentState == null || string.IsNullOrWhiteSpace(questId))
        {
            return;
        }

        DailyQuestDefinition quest = questCatalog.FindById(questId);
        DailyQuestProgressData progress = FindProgress(currentState, questId);
        if (quest == null
            || progress == null
            || progress.claimed
            || !quest.HasReward
            || progress.progress < quest.TargetCount)
        {
            return;
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
        }

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[DailyQuest_Root] ResultRewardGrantService was not found; the quest reward was not claimed.", this);
            return;
        }

        RewardItemStack[] reward = { new RewardItemStack(quest.RewardItem, quest.RewardCount) };
        if (!rewardGrantService.TryGrant(reward))
        {
            return;
        }

        progress.claimed = true;
        UiAudioFeedback.Present(UiAudioFeedback.RewardCue(reward), UiAudioFeedback.Begin());
        hasUnsavedChanges = true;
        RewardNotificationService.Invalidate();
        claimCountOutbox?.Enqueue(false);
        SaveCurrentState();
        RenderCurrentState();
        TryFlushClaimCountOutbox();
    }

    private void CacheAndPrepareRows()
    {
        rowFrames.Clear();
        if (questListContent == null)
        {
            return;
        }

        CacheAllQuestsRewardButton();

        DailyQuest_ListFrame template = rowPrefab;
        for (int index = 0; index < questListContent.childCount; index++)
        {
            Transform child = questListContent.GetChild(index);
            DailyQuest_ListFrame row = child.GetComponent<DailyQuest_ListFrame>();
            if (row != null)
            {
                rowFrames.Add(row);
                if (template == null)
                {
                    template = row;
                }
            }
        }

        if (template == null)
        {
            return;
        }

        while (rowFrames.Count < currentState.selectedQuestIds.Length)
        {
            DailyQuest_ListFrame clone = Instantiate(template, questListContent, false);
            clone.gameObject.SetActive(true);
            rowFrames.Add(clone);
        }
    }

    private void CacheAllQuestsRewardButton()
    {
        if (allQuestsRewardButton != null)
        {
            return;
        }

        Transform rewardCard = questListContent.Find("ListFrame04_f_Blue");
        if (rewardCard == null)
        {
            return;
        }

        rewardCard.gameObject.SetActive(true);
        allQuestsRewardButton = rewardCard.GetComponent<Button>();
        if (allQuestsRewardButton == null)
        {
            allQuestsRewardButton = rewardCard.gameObject.AddComponent<Button>();
        }

        UiSoundEmitter.Bind(allQuestsRewardButton);
        if (allQuestsRewardButton.targetGraphic == null)
        {
            allQuestsRewardButton.targetGraphic = rewardCard.GetComponent<Graphic>();
        }

        allQuestsRewardButton.onClick.RemoveListener(HandleAllQuestsRewardClaim);
        allQuestsRewardButton.onClick.AddListener(HandleAllQuestsRewardClaim);
        RewardRedDot.Bind(allQuestsRewardButton.transform, () => CanClaimCompletionReward, 10);
    }

    private void RefreshTotalProgress()
    {
        int completedCount = 0;
        for (int index = 0; index < currentState.selectedQuestIds.Length; index++)
        {
            DailyQuestDefinition quest = questCatalog.FindById(currentState.selectedQuestIds[index]);
            DailyQuestProgressData progress = quest != null ? FindProgress(currentState, quest.QuestId) : null;
            if (quest != null && progress != null && progress.progress >= quest.TargetCount)
            {
                completedCount++;
            }
        }

        if (completeAllOfTheDailyQuests_Slider != null)
        {
            completeAllOfTheDailyQuests_Slider.minValue = 0f;
            completeAllOfTheDailyQuests_Slider.maxValue = Mathf.Max(1, currentState.selectedQuestIds.Length);
            completeAllOfTheDailyQuests_Slider.value = completedCount;

            allQuestsProgressText ??= completeAllOfTheDailyQuests_Slider.GetComponentInChildren<TMP_Text>(true);
            if (allQuestsProgressText != null)
            {
                allQuestsProgressText.text = $"{completedCount}/{currentState.selectedQuestIds.Length}";
            }
        }

        if (allQuestsRewardButton != null)
        {
            bool allQuestsCompleted = currentState.selectedQuestIds.Length == Mathf.Max(1, questsPerDay)
                && completedCount == currentState.selectedQuestIds.Length;
            allQuestsRewardButton.interactable = allQuestsCompleted
                && !currentState.allQuestsRewardClaimed
                && questCatalog.HasAllQuestsReward;
        }
    }

    private void HandleAllQuestsRewardClaim()
    {
        EnsureStateForToday();
        if (currentState == null
            || questCatalog == null
            || currentState.allQuestsRewardClaimed
            || !questCatalog.HasAllQuestsReward
            || currentState.selectedQuestIds.Length != Mathf.Max(1, questsPerDay))
        {
            return;
        }

        for (int index = 0; index < currentState.selectedQuestIds.Length; index++)
        {
            string questId = currentState.selectedQuestIds[index];
            DailyQuestDefinition quest = questCatalog.FindById(questId);
            DailyQuestProgressData progress = FindProgress(currentState, questId);
            if (quest == null || progress == null || progress.progress < quest.TargetCount)
            {
                return;
            }
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
        }

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[DailyQuest_Root] ResultRewardGrantService was not found; the completion reward was not claimed.", this);
            return;
        }

        RewardItemStack[] reward =
        {
            new RewardItemStack(questCatalog.AllQuestsRewardItem, questCatalog.AllQuestsRewardCount)
        };
        if (!rewardGrantService.TryGrant(reward))
        {
            return;
        }

        currentState.allQuestsRewardClaimed = true;
        UiAudioFeedback.Present(UiAudioFeedback.RewardCue(reward), UiAudioFeedback.Begin());
        hasUnsavedChanges = true;
        RewardNotificationService.Invalidate();
        claimCountOutbox?.Enqueue(false);
        SaveCurrentState();
        RefreshTotalProgress();
        TryFlushClaimCountOutbox();
    }

    private void TryFlushClaimCountOutbox()
    {
        if (isFlushingClaimCountOutbox
            || claimCountOutbox == null
            || BackendSession.State != BackendSessionState.Ready
            || Time.unscaledTime < nextClaimCountRetryTime
            || string.IsNullOrWhiteSpace(claimCountOutbox.Peek()))
        {
            return;
        }

        isFlushingClaimCountOutbox = true;
        _ = FlushClaimCountOutboxAsync();
    }

    private async System.Threading.Tasks.Task FlushClaimCountOutboxAsync()
    {
        try
        {
            RemoteEconomyCoordinator coordinator = RemoteEconomyCoordinator.GetOrCreate();
            while (BackendSession.State == BackendSessionState.Ready)
            {
                string requestId = claimCountOutbox.Peek();
                if (string.IsNullOrWhiteSpace(requestId))
                {
                    break;
                }

                RemoteDailyQuestClaimCountResponse response =
                    await coordinator.RecordDailyQuestClaimCountAsync(requestId);
                if (response == null || !string.Equals(response.requestId, requestId, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The daily quest claim-count response did not match its request.");
                }

                claimCountOutbox.Remove(requestId);
            }

            nextClaimCountRetryTime = 0f;
        }
        catch (Exception exception)
        {
            nextClaimCountRetryTime = Time.unscaledTime + 30f;
            Debug.LogWarning(
                $"[DailyQuest_Root] Claim-count sync failed; the local outbox will retry later. {exception.Message}",
                this);
        }
        finally
        {
            isFlushingClaimCountOutbox = false;
        }
    }

    private void RefreshResetTime()
    {
        if (endsIn_time == null)
        {
            return;
        }

        TimeSpan remaining = DailyDealsCalendar.GetTimeUntilNextReset(DateTimeOffset.UtcNow);
        int totalSeconds = Mathf.Max(0, (int)remaining.TotalSeconds);
        int hours = totalSeconds / 3600;
        int minutes = totalSeconds % 3600 / 60;
        int seconds = totalSeconds % 60;
        endsIn_time.text = $"{hours}h {minutes}m {seconds}s";
    }

    private static DailyQuestProgressData FindProgress(DailyQuestStateData state, string questId)
    {
        if (state?.questProgress == null || string.IsNullOrWhiteSpace(questId))
        {
            return null;
        }

        for (int index = 0; index < state.questProgress.Length; index++)
        {
            DailyQuestProgressData progress = state.questProgress[index];
            if (progress != null && string.Equals(progress.questId, questId, StringComparison.Ordinal))
            {
                return progress;
            }
        }

        return null;
    }
}
