using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

[RequireComponent(typeof(ResultRewardGrantService))]
public class ResultManager : MonoBehaviour
{
    public Animator resultIconAnim;

    [Header("Result Presentation")]
    [SerializeField] private Image resultBadgeImage;
    [SerializeField] private Sprite victoryBadgeSprite;
    [SerializeField] private Sprite defeatBadgeSprite;
    [SerializeField] private Image resultRibbonImage;
    [SerializeField] private Sprite victoryRibbonSprite;
    [SerializeField] private Sprite defeatRibbonSprite;
    [SerializeField] private TMP_Text resultTitleText;
    [SerializeField] private StageClearEffects stageClearEffects;
    [SerializeField] private StageDefeatEffects stageDefeatEffects;

    [Header("Reward")]
    [SerializeField] private ResultContentType contentType = ResultContentType.Survival;
    [SerializeField] private ResultRewardProfile rewardProfile;
    [SerializeField] private ResultRewardGrantService rewardGrantService;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private GameTimeManager gameTimeManager;
    [SerializeField] private Transform itemFrameRoot;
    [SerializeField] private ItemFrameData itemFramePrefab;
    [SerializeField] private ItemReward_Popup itemRewardPopup;
    public GameObject rewardTextOjbect;

    [Header("Animation")]
    [SerializeField] private string resultIconPlayTrigger = "Play";
    [SerializeField] private string itemFrameShowTrigger = "Play";
    [SerializeField, Min(0f)] private float itemFrameRevealIntervalSeconds = 0.5f;
    [SerializeField] private bool useUnscaledAnimatorTime = true;
    [SerializeField, Min(0f)] private float minimumResultLoadingSeconds = 0.3f;

    readonly List<ItemFrameData> rewardFrames = new();
    readonly List<RewardItemStack> pendingRewards = new();
    readonly LocalizedString localizedResultTitle = new("Stage", "result.defeat");
    ResultFinishReason pendingFinishReason = ResultFinishReason.Defeat;
    Coroutine rewardRevealRoutine;
    SeasonBossResultScoreView bossScoreView;
    StageSpawnProfile pendingStageProfile;
    bool pendingRewardsGranted;
    UiAudioTicket rewardAudioTicket;
    bool rewardAudioPlayed;
    bool hasPreparedPendingResult;
    bool hasPresentedResult;
    bool isResultSaveInProgress;
    Task<bool> resultSaveTask;
    GameObject settlementStatus;
    TMP_Text settlementMessage;
    Button settlementRetry;
    PlayerProgressionReceipt progressionReceipt;

    public IReadOnlyList<RewardItemStack> PendingRewards => pendingRewards;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeGameState();

        if (gameStateManager != null
            && gameStateManager.CurrentState == GameState.Ready
            && hasPresentedResult)
        {
            ResetResultState();
        }

        RefreshResultTitle();
        localizedResultTitle.StringChanged += ApplyResultTitle;
    }

    private void OnDisable()
    {
        AudioStateBridge.NotifyResultClosed(this);
        localizedResultTitle.StringChanged -= ApplyResultTitle;
        stageClearEffects?.Stop();
        stageDefeatEffects?.Stop();
        StopRewardRevealRoutine();
        UnsubscribeGameState();
    }

    public void ShowResult()
    {
        ShowResult(ResultFinishReason.Defeat);
    }

    public void ShowResult(bool isClear)
    {
        ShowResult(isClear ? ResultFinishReason.Clear : ResultFinishReason.Defeat);
    }

    public void ShowResult(bool isClear, StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        ShowResult(isClear ? ResultFinishReason.Clear : ResultFinishReason.Defeat, stageProfile, currentHealth, maxHealth);
    }

    public void ShowSurvivalDefeatResult()
    {
        ShowResult(ResultFinishReason.Defeat);
    }

    public void ShowSurvivalGiveUpResult()
    {
        StageSpawnProfile stageProfile = FindCurrentStageProfile();
        if (stageProfile != null)
        {
            ShowSurvivalGiveUpResult(stageProfile);
            return;
        }

        ShowResult(ResultFinishReason.GiveUp);
    }

    public void ShowSurvivalGiveUpResult(StageSpawnProfile stageProfile)
    {
        ShowResult(ResultFinishReason.GiveUp, stageProfile, 0f, 0f);
    }

    public void ShowClearResult(StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        ShowResult(ResultFinishReason.Clear, stageProfile, currentHealth, maxHealth);
    }

    /// <summary>
    /// Shows the current content-versioned clear reward preview after the
    /// backend has already committed the matching reward transaction. The
    /// local reward grant path must stay disabled here: the refreshed wallet
    /// and skill caches are the only source of truth for this result.
    /// </summary>
    public void ShowServerConfirmedClearResult(
        StageSpawnProfile stageProfile,
        float currentHealth,
        float maxHealth)
    {
        CacheReferences();

        pendingStageProfile = stageProfile;
        pendingRewards.Clear();
        AddRewardStacks(GetStageRewards(
            ResultFinishReason.Clear,
            stageProfile,
            currentHealth,
            maxHealth));

        pendingRewardsGranted = true;
        hasPreparedPendingResult = true;
        pendingFinishReason = ResultFinishReason.Clear;
        PresentPreparedResult();
    }

    /// <summary>
    /// A remote stage run was abandoned. The current server contract grants no
    /// give-up reward, so showing local content rewards here would create a
    /// second, client-authoritative economic path.
    /// </summary>
    public void ShowRemoteGiveUpResultWithoutLocalRewards(StageSpawnProfile stageProfile)
    {
        CacheReferences();

        pendingStageProfile = stageProfile;
        pendingRewards.Clear();
        pendingRewardsGranted = true;
        hasPreparedPendingResult = true;
        pendingFinishReason = ResultFinishReason.GiveUp;
        PresentPreparedResult();
    }

    public void ShowResult(ResultFinishReason finishReason)
    {
        BeginResult(finishReason, null, 0f, 0f);
    }

    public void ShowResult(ResultFinishReason finishReason, StageSpawnProfile stageProfile, float currentHealth, float maxHealth)
    {
        BeginResult(finishReason, stageProfile, currentHealth, maxHealth);
    }

    void BeginResult(
        ResultFinishReason finishReason,
        StageSpawnProfile stageProfile,
        float currentHealth,
        float maxHealth)
    {
        if (hasPresentedResult || isResultSaveInProgress)
        {
            return;
        }

        CacheReferences();
        StageSpawnProfile activeProfile = stageProfile != null ? stageProfile : FindCurrentStageProfile();
        pendingStageProfile = activeProfile;
        if (PlayerProgressionClient.UsesServerProgression && activeProfile != null)
        {
            pendingFinishReason = finishReason;
            pendingRewards.Clear();
            pendingRewardsGranted = true; // Only the server settlement may grant these rewards.
            hasPreparedPendingResult = true;
            isResultSaveInProgress = true;
            int elapsed = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
            if (finishReason == ResultFinishReason.Clear)
                elapsed = Mathf.Max(elapsed, Mathf.CeilToInt(activeProfile.TargetDurationSeconds));
            int waves = BattleWaveProgress.GetCompletedWaves(elapsed);
            int health = maxHealth > 0 ? Mathf.Clamp(Mathf.FloorToInt(currentHealth / maxHealth * 1000f), 0, 1000) : 0;
            if (finishReason == ResultFinishReason.Clear && currentHealth >= maxHealth && maxHealth > 0) health = 1000;
            BossRunSession boss = FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include);
            int damageEvents = activeProfile.LocalOnlyResult && boss != null ? boss.ValidDamageEvents : 0;
            if (activeProfile.LocalOnlyResult && boss != null) boss.TryFinishRun();
            resultSaveTask = SettleThenPresentAsync(activeProfile, finishReason, elapsed, waves, health,
                damageEvents, currentHealth, maxHealth);
            return;
        }
        if (activeProfile != null && activeProfile.LocalOnlyResult)
        {
            BossRunSession bossRun = FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include);
            if (bossRun != null && bossRun.Content != null
                && bossRun.Content.CombatProfile == activeProfile)
                bossRun.TryFinishRun();

            pendingFinishReason = finishReason;
            pendingRewards.Clear();
            pendingRewardsGranted = true;
            hasPreparedPendingResult = true;
            PresentPreparedResult();
            return;
        }

        if (!hasPreparedPendingResult)
        {
            pendingFinishReason = finishReason;
            pendingRewards.Clear();
            pendingRewardsGranted = false;

            if (stageProfile != null)
            {
                AddRewardStacks(GetStageRewards(
                    finishReason,
                    stageProfile,
                    currentHealth,
                    maxHealth));
            }
            else if (rewardProfile != null)
            {
                pendingRewards.AddRange(rewardProfile.Calculate(BuildRewardContext(finishReason)));
            }

            if (!GrantPendingRewardsBeforeSave())
            {
                return;
            }

            hasPreparedPendingResult = true;
        }

        isResultSaveInProgress = true;
        resultSaveTask = SaveThenPresentResultAsync();
    }

    bool GrantPendingRewardsBeforeSave()
    {
        if (pendingRewards.Count == 0)
        {
            pendingRewardsGranted = true;
            return true;
        }

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[ResultManager] ResultRewardGrantService reference is missing.", this);
            return false;
        }

        if (!rewardGrantService.TryGrant(pendingRewards))
        {
            Debug.LogWarning("[ResultManager] Pending rewards could not be granted; result UI was withheld.", this);
            return false;
        }

        pendingRewardsGranted = true;
        return true;
    }

    async Task<bool> SaveThenPresentResultAsync()
    {
        const int maxAttempts = 3;
        Exception lastException = null;
        bool persistenceConfirmed = false;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (!RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                {
                    throw new InvalidOperationException(
                        "A ready server-backed session is required before presenting the stage result.");
                }

                await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(
                    RemotePlayerSnapshotSaveTrigger.StageEnded);

                persistenceConfirmed = true;
                break;
            }
            catch (Exception exception)
            {
                lastException = exception;
                Debug.LogWarning(
                    $"[ResultManager] Stage-end persistence attempt {attempt}/{maxAttempts} failed. " +
                    exception.Message,
                    this);

                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt));
                }
            }
        }

        isResultSaveInProgress = false;
        if (!persistenceConfirmed)
        {
            Debug.LogError(
                "[ResultManager] Result UI was withheld because stage-end persistence was not confirmed. " +
                lastException?.Message,
                this);
            return false;
        }

        try
        {
            PresentPreparedResult();
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[ResultManager] Stage-end persistence succeeded, but the result UI could not be presented. " +
                exception.Message,
                this);
            return false;
        }
    }

    public async Task<bool> EnsureStageEndPersistenceAsync()
    {
        if (hasPresentedResult)
        {
            return true;
        }

        return resultSaveTask != null && await resultSaveTask;
    }

    async Task<bool> SettleThenPresentAsync(StageSpawnProfile profile, ResultFinishReason finish,
        int elapsed, int waves, int health, int damageEvents, float currentHealth, float maxHealth)
    {
        HideSettlementStatus();
        try
        {
            PlayerProgressionClient client = PlayerProgressionClient.GetOrCreate();
            using (PlayLoading.BeginBackendRequest())
            {
                // Run the short minimum display time alongside settlement, including at timeScale 0.
                Task minimumDisplay = Task.Delay(TimeSpan.FromSeconds(Mathf.Max(0f, minimumResultLoadingSeconds)));
                progressionReceipt = await client.SettleAsync(profile, finish, elapsed, waves, health, damageEvents);
                if (this == null) return false;
                AddConfirmedRewards(progressionReceipt, profile);
                if (finish == ResultFinishReason.Clear && !profile.LocalOnlyResult)
                {
                    DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.StageClears);
                    ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.HighestStage);
                }
                await minimumDisplay;
            }

            await PlayLoading.WaitUntilHiddenAsync();
            if (this == null) return false;
            PresentPreparedResult();
            // The rewards are committed. Acknowledgement must not cover or delay Victory.
            try
            {
                using (PlayLoading.SuppressBackendRequestOverlay())
                    await client.AcknowledgeAsync(progressionReceipt);
            }
            catch (Exception exception) { Debug.LogWarning("[PlayerProgression] Receipt acknowledgement is pending: " + exception.Message); }
            return true;
        }
        catch (Exception exception)
        {
            if (this != null && !hasPresentedResult)
                ShowSettlementFailure(() =>
                {
                    if (isResultSaveInProgress) return;
                    isResultSaveInProgress = true;
                    resultSaveTask = SettleThenPresentAsync(profile, finish, elapsed, waves, health, damageEvents, currentHealth, maxHealth);
                });
            Debug.LogWarning("[ResultManager] Battle settlement needs retry: " + exception.Message);
            return false;
        }
        finally
        {
            if (this != null)
            {
                isResultSaveInProgress = false;
            }
        }
    }

    void AddConfirmedRewards(PlayerProgressionReceipt receipt, StageSpawnProfile profile)
    {
        if (profile != null && profile.LocalOnlyResult)
            return;
        MailRewardCatalog catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        foreach (RemoteGrantedBattleReward granted in receipt.grantedRewards ?? Array.Empty<RemoteGrantedBattleReward>())
        {
            if (granted == null || granted.count <= 0) continue;
            RewardItemData item = catalog != null ? catalog.Find(granted.itemId) : null;
            // The local stage definition is used only to resolve artwork by ID,
            // never to determine the committed quantity or reward selection.
            if (item == null && profile != null)
            {
                foreach (var candidate in profile.ResultReward.PerfectClearRewards)
                    if (candidate.Item != null && candidate.Item.ItemId == granted.itemId) { item = candidate.Item; break; }
                if (item == null)
                    foreach (var candidate in profile.ResultReward.ClearRewards)
                        if (candidate.Item != null && candidate.Item.ItemId == granted.itemId) { item = candidate.Item; break; }
            }
            if (item != null) AddOrMergeReward(new RewardItemStack(item, granted.count));
            else Debug.LogWarning("[ResultManager] No display asset for confirmed reward " + granted.itemId);
        }

        if (receipt.earnedExp > 0)
        {
            RewardItemData playerExp = Resources.Load<RewardItemData>("RewardItem_PlayerExp");
            if (playerExp != null)
                AddOrMergeReward(new RewardItemStack(playerExp, receipt.earnedExp));
            else
                Debug.LogWarning("[ResultManager] No display asset for confirmed player EXP.");
        }
    }

    void ShowSettlementFailure(Action retry)
    {
        if (settlementStatus == null)
        {
            settlementStatus = new GameObject("BattleSettlement", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = settlementStatus.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 29900;
            CanvasScaler scaler = settlementStatus.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            GameObject dim = new("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(settlementStatus.transform, false);
            PlayerContentGate.Stretch((RectTransform)dim.transform);
            dim.GetComponent<Image>().color = new Color(0.025f, 0.05f, 0.12f, 0.94f);
            settlementMessage = PlayerContentGate.Text(dim.transform, "Message", "", 39, TextAlignmentOptions.Center);
            PlayerContentGate.Stretch(settlementMessage.rectTransform, 90, 90, 750, 750);
            GameObject button = new("Retry", typeof(RectTransform), typeof(Image), typeof(Button));
            button.transform.SetParent(dim.transform, false);
            RectTransform rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.38f);
            rect.sizeDelta = new Vector2(420, 100);
            button.GetComponent<Image>().color = new Color(0.12f, 0.45f, 0.8f);
            settlementRetry = button.GetComponent<Button>();
            UiSoundEmitter.Bind(settlementRetry);
            TMP_Text label = PlayerContentGate.Text(button.transform, "Label", ProjectSLocalization.Runtime("result.retry"), 36, TextAlignmentOptions.Center, UiTextRole.Action);
            PlayerContentGate.Stretch(label.rectTransform);
        }
        settlementStatus.SetActive(true);
        settlementMessage.text = ProjectSLocalization.Runtime("result.settlement_failed");
        settlementRetry.onClick.RemoveAllListeners();
        if (retry != null) settlementRetry.onClick.AddListener(() => retry());
    }

    void HideSettlementStatus()
    {
        if (settlementStatus != null) settlementStatus.SetActive(false);
    }

    void OnDestroy()
    {
        if (settlementStatus != null) Destroy(settlementStatus);
    }

    void PresentPreparedResult()
    {
        if (hasPresentedResult)
        {
            return;
        }

        UpdateResultPresentation();

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        AudioStateBridge.NotifyResultPresentation(this);
        rewardAudioTicket = UiAudioFeedback.Begin(progressionReceipt?.ReceiptId);
        PrepareRewardFrames();
        ShowBossScoreIfNeeded();
        PlayResultIconAnimation();
        PlayResultEffects();
        UiAudioFeedback.Present(pendingFinishReason == ResultFinishReason.Clear
            ? ProjectS.Audio.SoundId.StageClear : ProjectS.Audio.SoundId.StageDefeat, rewardAudioTicket);
        hasPresentedResult = true;
    }

    void PlayResultEffects()
    {
        stageClearEffects?.Stop();
        stageDefeatEffects?.Stop();
        RectTransform badge = resultBadgeImage != null ? resultBadgeImage.rectTransform : null;
        if (pendingFinishReason == ResultFinishReason.Clear)
        {
            stageClearEffects?.Play(badge);
        }
        else if (pendingFinishReason == ResultFinishReason.Defeat
            || pendingFinishReason == ResultFinishReason.GiveUp)
        {
            stageDefeatEffects?.Play(badge);
        }
    }

    public void ShowRewardFramesFromAnimationEvent()
    {
        ShowRewardFrames();
    }

    public void ShowRewardFrames()
    {
        StopRewardRevealRoutine();
        if (rewardFrames.Count > 0)
            rewardRevealRoutine = StartCoroutine(ShowRewardFramesRoutine());
    }

    public void GrantPendingRewards()
    {
        if (pendingRewardsGranted || pendingRewards.Count == 0)
        {
            return;
        }

        CacheReferences();

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[ResultManager] ResultRewardGrantService reference is missing.", this);
            return;
        }

        if (rewardGrantService.TryGrant(pendingRewards))
        {
            pendingRewardsGranted = true;
        }
        else
        {
            Debug.LogWarning("[ResultManager] Pending rewards could not be granted.", this);
        }
    }

    private ResultRewardContext BuildRewardContext(ResultFinishReason finishReason)
    {
        int survivedSeconds = gameTimeManager != null ? gameTimeManager.ElapsedTotalSeconds : 0;
        return new ResultRewardContext(contentType, 0, survivedSeconds, finishReason);
    }

    private IReadOnlyList<RewardItemStack> GetStageRewards(
        ResultFinishReason finishReason,
        StageSpawnProfile stageProfile,
        float currentHealth,
        float maxHealth)
    {
        if (stageProfile != null && stageProfile.LocalOnlyResult)
            return Array.Empty<RewardItemStack>();
        StageResultReward resultReward = stageProfile != null ? stageProfile.ResultReward : null;
        if (resultReward == null)
        {
            return System.Array.Empty<RewardItemStack>();
        }

        bool isPerfectClear = finishReason == ResultFinishReason.Clear && currentHealth == maxHealth;
        return resultReward.GetRewards(finishReason, isPerfectClear);
    }

    private void AddRewardStacks(IReadOnlyList<RewardItemStack> rewards)
    {
        if (rewards == null)
        {
            return;
        }

        for (int i = 0; i < rewards.Count; i++)
        {
            AddOrMergeReward(rewards[i]);
        }
    }

    private void AddOrMergeReward(RewardItemStack stack)
    {
        if (!stack.IsValid)
        {
            return;
        }

        for (int i = 0; i < pendingRewards.Count; i++)
        {
            RewardItemStack existing = pendingRewards[i];
            if (existing.Item != stack.Item)
            {
                continue;
            }

            pendingRewards[i] = new RewardItemStack(existing.Item, existing.Count + stack.Count);
            return;
        }

        pendingRewards.Add(stack);
    }

    private StageSpawnProfile FindCurrentStageProfile()
    {
        MonsterManager monsterManager = FindFirstObjectByType<MonsterManager>(FindObjectsInactive.Include);
        return monsterManager != null ? monsterManager.CurrentSpawnProfile : null;
    }

    private void HandleGameStateChanged(GameState state)
    {
        if (state == GameState.Ready && hasPresentedResult)
        {
            ResetResultState();
            return;
        }

        if (contentType != ResultContentType.Survival || state != GameState.GameOver)
        {
            return;
        }

        ShowSurvivalDefeatResult();
    }

    void ResetResultState()
    {
        if (bossScoreView != null)
            bossScoreView.gameObject.SetActive(false);
        pendingStageProfile = null;
        stageClearEffects?.Stop();
        stageDefeatEffects?.Stop();
        StopRewardRevealRoutine();
        pendingRewards.Clear();
        pendingFinishReason = ResultFinishReason.Defeat;
        pendingRewardsGranted = false;
        rewardAudioTicket = default;
        rewardAudioPlayed = false;
        hasPreparedPendingResult = false;
        hasPresentedResult = false;
        isResultSaveInProgress = false;
        resultSaveTask = null;
        progressionReceipt = null;
        HideSettlementStatus();
    }

    private void PrepareRewardFrames()
    {
        StopRewardRevealRoutine();
        ClearRewardFrameChildren();
        rewardFrames.Clear();
        bool scoreOnly = pendingStageProfile != null && pendingStageProfile.LocalOnlyResult;
        if (itemFrameRoot != null)
            itemFrameRoot.gameObject.SetActive(!scoreOnly);
        if (scoreOnly)
        {
            pendingRewards.Clear();
            if (rewardTextOjbect != null) rewardTextOjbect.SetActive(false);
            return;
        }

        if (pendingRewards.Count <= 0 || itemFramePrefab == null)
        {
            return;
        }

        Transform parent = GetItemFrameRoot();
        if (parent == null)
        {
            return;
        }

        for (int i = 0; i < pendingRewards.Count; i++)
        {
            ItemFrameData frame = Instantiate(itemFramePrefab, parent);
            frame.gameObject.SetActive(false);
            frame.SetItemRewardPopup(itemRewardPopup);
            frame.Bind(pendingRewards[i]);
            rewardFrames.Add(frame);
        }
        if (rewardTextOjbect != null)
            rewardTextOjbect.SetActive(false);
    }

    private void ShowBossScoreIfNeeded()
    {
        if (bossScoreView != null)
            bossScoreView.gameObject.SetActive(false);
        StageSpawnProfile profile = pendingStageProfile != null ? pendingStageProfile : FindCurrentStageProfile();
        if (profile == null || !profile.LocalOnlyResult)
            return;

        RectTransform rewardArea = GetItemFrameRoot() as RectTransform;
        BossRunSession session = FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include);
        if (rewardArea == null || rewardArea.parent == null || session == null
            || session.Content == null || session.Content.CombatProfile != profile)
            return;

        if (rewardTextOjbect != null)
            rewardTextOjbect.SetActive(false);
        if (bossScoreView == null)
        {
            var prefab = Resources.Load<SeasonBossResultScoreView>(SeasonBossResultScoreView.ResourcePath);
            if (prefab == null)
            {
                Debug.LogError("[ResultManager] Season boss result score prefab is missing.", this);
                return;
            }
            bossScoreView = Instantiate(prefab, rewardArea.parent, false);
        }
        bossScoreView.PositionAt(rewardArea);
        bossScoreView.Bind(session.CurrentScore, Math.Max(session.CurrentScore, session.BestScore), session.IsNewBest);
        bossScoreView.gameObject.SetActive(true);
    }
    public void ShowRewardText()
    {
        StageSpawnProfile profile = pendingStageProfile != null ? pendingStageProfile : FindCurrentStageProfile();
        if (rewardTextOjbect != null && (profile == null || !profile.LocalOnlyResult))
            rewardTextOjbect.SetActive(true);
    }
    [SerializeField, Min(0f)] private float firstItemFrameRevealDelaySeconds = 0.5f;

    private IEnumerator ShowRewardFramesRoutine()
    {
       
        if (firstItemFrameRevealDelaySeconds > 0f)
        {
            yield return new WaitForSecondsRealtime(firstItemFrameRevealDelaySeconds);
        }
        for (int i = 0; i < rewardFrames.Count; i++)
        {
            ItemFrameData frame = rewardFrames[i];
            if (frame == null)
            {
                continue;
            }

            frame.gameObject.SetActive(true);
            if (!rewardAudioPlayed && pendingRewardsGranted)
            {
                rewardAudioPlayed = true;
                UiAudioFeedback.Present(UiAudioFeedback.RewardCue(pendingRewards), rewardAudioTicket);
            }
            frame.PlayShowAnimation(itemFrameShowTrigger, useUnscaledAnimatorTime);

            if (itemFrameRevealIntervalSeconds > 0f && i < rewardFrames.Count - 1)
            {
                yield return new WaitForSecondsRealtime(itemFrameRevealIntervalSeconds);
            }
        }

        rewardRevealRoutine = null;
    }

    private void ClearRewardFrameChildren()
    {
        Transform parent = GetItemFrameRoot();
        if (parent == null)
        {
            return;
        }

        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Destroy(parent.GetChild(i).gameObject);
        }
    }

    private void UpdateResultPresentation()
    {
        bool isClear = pendingFinishReason == ResultFinishReason.Clear;
        Sprite badgeSprite = isClear ? victoryBadgeSprite : defeatBadgeSprite;
        if (resultBadgeImage != null && badgeSprite != null)
        {
            resultBadgeImage.sprite = badgeSprite;
            resultBadgeImage.SetNativeSize();
        }

        Sprite ribbonSprite = isClear ? victoryRibbonSprite : defeatRibbonSprite;
        if (resultRibbonImage != null && ribbonSprite != null)
        {
            resultRibbonImage.sprite = ribbonSprite;
        }

        RefreshResultTitle();
    }

    void RefreshResultTitle()
    {
        if (resultTitleText == null) return;
        bool isClear = pendingFinishReason == ResultFinishReason.Clear;
        // Keep the selected language visible while its String Table is loading.
        ApplyResultTitle(isClear
            ? ProjectSLocalization.Runtime("result.victory")
            : ProjectSLocalization.Runtime("result.defeat"));
        localizedResultTitle.TableEntryReference = isClear ? "result.victory" : "result.defeat";
        if (isActiveAndEnabled) localizedResultTitle.RefreshString();
    }

    void ApplyResultTitle(string title)
    {
        if (resultTitleText == null || string.IsNullOrWhiteSpace(title)) return;
        resultTitleText.text = title;
        resultTitleText.textWrappingMode = TextWrappingModes.NoWrap;
        resultTitleText.raycastTarget = false;
        // Match the lobby and stage titles, including their locale-specific outline material.
        UiTextStyle.SetRole(resultTitleText, UiTextRole.Title);
        UiTextStyle.SetKoreanRole(resultTitleText, UiTextRole.Display);
    }

    private void PlayResultIconAnimation()
    {
        if (resultIconAnim == null)
        {
            ShowRewardFrames();
            return;
        }

        if (useUnscaledAnimatorTime)
        {
            resultIconAnim.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        if (!string.IsNullOrWhiteSpace(resultIconPlayTrigger))
        {
            resultIconAnim.ResetTrigger(resultIconPlayTrigger);
            resultIconAnim.SetTrigger(resultIconPlayTrigger);
        }
        else
        {
            resultIconAnim.Play(0, 0, 0f);
        }
    }

    private Transform GetItemFrameRoot()
    {
        if (itemFrameRoot != null)
        {
            return itemFrameRoot;
        }

        Debug.LogWarning("[ResultManager] Item frame root reference is missing.", this);
        return null;
    }

    private void CacheReferences()
    {
        if (rewardGrantService == null)
        {
            rewardGrantService = GetComponent<ResultRewardGrantService>();
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>();
        }

        InGameTopSlider hud = FindFirstObjectByType<InGameTopSlider>(FindObjectsInactive.Include);
        if (hud != null && hud.GameClock != null)
            gameTimeManager = hud.GameClock;
        else if (gameTimeManager == null)
        {
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
        }

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    private void StopRewardRevealRoutine()
    {
        if (rewardRevealRoutine == null)
        {
            return;
        }

        StopCoroutine(rewardRevealRoutine);
        rewardRevealRoutine = null;
    }

    private void SubscribeGameState()
    {
        if (gameStateManager == null)
        {
            return;
        }

        gameStateManager.StateChanged -= HandleGameStateChanged;
        gameStateManager.StateChanged += HandleGameStateChanged;
    }

    private void UnsubscribeGameState()
    {
        if (gameStateManager == null)
        {
            return;
        }

        gameStateManager.StateChanged -= HandleGameStateChanged;
    }
}
