using System;
using System.Threading;
using System.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class DailyLoginBonus : MonoBehaviour
{
    const string LocalStateKey = "project_s.daily_login.v1";
    static readonly Color ClaimedDividerColor = new Color32(0x82, 0x99, 0xB4, 0xFF);
    static readonly Color UnclaimedDividerColor = new Color32(0x08, 0x6C, 0xF4, 0xFF);
    static readonly Color ClaimedDayTextColor = new Color32(0x8D, 0xA2, 0xBB, 0xFF);
    static readonly Color UnclaimedDayTextColor = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
    const float ClaimedCountAlpha = 130f / 255f;

    [Serializable]
    public struct DailyReward
    {
        public RewardItemData item;
        [Min(1)] public int count;
    }

    [Serializable]
    sealed class LocalState
    {
        public int nextDay = 1;
        public string lastClaimDayKey;
    }

    public DailyLoginBonus_List[] lists; // Days 1–6, in order.
    public Image lastDayBonus_Icon;
    public TMP_Text lastDayBonus_count;
    public Image lastDayBonus_CheckIcon;
    [SerializeField] private RectTransform lastDayBonus_Root;
    [SerializeField] private Image lastDayBonus_Bg;
    [SerializeField] private DailyReward[] rewards;
    [SerializeField] private ItemReward_Popup itemRewardPopup;
    [SerializeField] private ShopBoxManager shopBoxManager;
    [SerializeField] private ResultRewardGrantService localGrantService;

    [Header("Open Animation")]
    [SerializeField, Range(0.1f, 1f)] private float startScale = 0.88f;
    [SerializeField, Range(1f, 1.3f)] private float overshootScale = 1.08f;
    [SerializeField, Min(0.01f)] private float growDuration = 0.18f;
    [SerializeField, Min(0.01f)] private float settleDuration = 0.12f;

    RemoteDailyLoginState state;
    Sequence openSequence;
    Vector3 originalScale;
    CancellationTokenSource lifetime;
    bool claimInProgress;
    bool refreshInProgress;
    string refreshedDayKey;
    float nextRefreshAttemptAt;
    double receivedAt = double.NegativeInfinity;
    int stateRevision;

    public bool HasAvailableReward
    {
        get
        {
            if (!HasValidServerState(state) || !state.claimable || rewards == null
                || state.nextDay > rewards.Length) return false;
            if (BackendSession.State == BackendSessionState.Ready
                && (Time.realtimeSinceStartupAsDouble - receivedAt > 300
                    || refreshedDayKey != DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow))) return false;
            DailyReward reward = rewards[state.nextDay - 1];
            return RewardAvailability.CanReceive(reward.item, reward.count);
        }
    }

    // Called by the always-active notification owner, including while this popup is closed.
    public void PrepareRewardNotifications(CancellationToken token)
    {
        if (claimInProgress) return;
        string today = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        if (BackendSession.State == BackendSessionState.Bypassed)
        {
            state = LoadLocalState();
            return;
        }
        if (BackendSession.State == BackendSessionState.Ready && !refreshInProgress
            && (!HasValidServerState(state) || refreshedDayKey != today || Time.realtimeSinceStartupAsDouble - receivedAt >= 60)
            && Time.unscaledTime >= nextRefreshAttemptAt)
            _ = RefreshServerStateAsync(token);
    }

    public void ResetRewardNotificationState()
    {
        stateRevision++;
        state = null;
        refreshedDayKey = null;
        receivedAt = double.NegativeInfinity;
        nextRefreshAttemptAt = 0;
    }

    public void AdoptRewardNotificationState(RemoteDailyLoginState value)
    {
        stateRevision++;
        state = HasValidServerState(value) ? value : null;
        receivedAt = Time.realtimeSinceStartupAsDouble;
        refreshedDayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        if (isActiveAndEnabled) RefreshView();
        RewardNotificationService.Invalidate();
    }

    void Awake()
    {
        originalScale = transform.localScale;
        BindButtons();
        CacheReferences();
    }

    void OnEnable()
    {
        PlayOpenAnimation();
        lifetime = new CancellationTokenSource();
        CacheReferences();
        BackendSession.StateChanged += HandleSessionStateChanged;
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        HandleSessionStateChanged(BackendSession.State);
    }

    void OnDisable()
    {
        StopOpenAnimation();
        BackendSession.StateChanged -= HandleSessionStateChanged;
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
    }

    void PlayOpenAnimation()
    {
        StopOpenAnimation();
        transform.localScale = originalScale * startScale;
        openSequence = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .Append(transform.DOScale(originalScale * overshootScale, growDuration)
                .SetEase(Ease.OutCubic))
            .Append(transform.DOScale(originalScale, settleDuration)
                .SetEase(Ease.InOutSine));
    }

    void StopOpenAnimation()
    {
        if (openSequence != null && openSequence.IsActive())
        {
            openSequence.Kill();
        }

        openSequence = null;
        transform.localScale = originalScale;
    }

    void Update()
    {
        if (lifetime == null || claimInProgress)
        {
            return;
        }

        string today = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        if (BackendSession.State == BackendSessionState.Ready
            && today != refreshedDayKey
            && !refreshInProgress
            && Time.unscaledTime >= nextRefreshAttemptAt)
        {
            _ = RefreshServerStateAsync(lifetime.Token);
        }
        else if (BackendSession.State == BackendSessionState.Bypassed
            && state?.serverDayKey != today)
        {
            state = LoadLocalState();
            RefreshView();
        }
    }

    void HandleSessionStateChanged(BackendSessionState sessionState)
    {
        if (lifetime == null)
        {
            return;
        }

        nextRefreshAttemptAt = 0f;
        if (sessionState == BackendSessionState.Ready)
        {
            RemoteDailyLoginState snapshotState = RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot?.dailyLogin
                ?? BackendSession.EconomySnapshot?.dailyLogin;
            if (state == null) AdoptRewardNotificationState(snapshotState);
            RefreshView();
            _ = RefreshServerStateAsync(lifetime.Token);
        }
        else
        {
            state = sessionState == BackendSessionState.Bypassed ? LoadLocalState() : null;
            RefreshView();
        }
    }

    void BindButtons()
    {
        if (lists != null)
        {
            for (int index = 0; index < lists.Length; index++)
            {
                DailyLoginBonus_List list = lists[index];
                if (list == null)
                {
                    continue;
                }

                int day = index + 1;
                Button button = list.GetComponent<Button>() ?? list.gameObject.AddComponent<Button>();
                UiSoundEmitter.Bind(button);
                button.transition = Selectable.Transition.None;
                button.targetGraphic = list.bg;
                button.onClick.AddListener(() => OnRewardClicked(day));
            }
        }

        if (lastDayBonus_Root == null && lastDayBonus_Icon != null)
        {
            lastDayBonus_Root = lastDayBonus_Icon.transform.parent?.parent as RectTransform;
        }
        if (lastDayBonus_Root != null)
        {
            Button button = lastDayBonus_Root.GetComponent<Button>()
                ?? lastDayBonus_Root.gameObject.AddComponent<Button>();
            UiSoundEmitter.Bind(button);
            button.transition = Selectable.Transition.None;
            button.targetGraphic = lastDayBonus_Bg;
            button.onClick.AddListener(() => OnRewardClicked(7));
        }
    }

    async Task RefreshServerStateAsync(CancellationToken token)
    {
        if (refreshInProgress)
        {
            return;
        }

        refreshInProgress = true;
        int revision = stateRevision;
        string requestedDayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        try
        {
            RemoteDailyLoginState latest;
            using (PlayLoading.SuppressBackendRequestOverlay())
                latest = await RemoteEconomyCoordinator.GetOrCreate().LoadDailyLoginStateAsync(token);
            if (token.IsCancellationRequested || this == null || revision != stateRevision)
            {
                return;
            }

            if (!HasValidServerState(latest))
            {
                state = null;
                RefreshView();
                throw new InvalidOperationException(
                    "The backend returned an incomplete daily login state (serverDayKey is missing).");
            }

            state = latest;
            receivedAt = Time.realtimeSinceStartupAsDouble;
            RewardNotificationService.Invalidate();
            // Use the requested client day to avoid a retry every frame when
            // this device's clock differs from the server clock.
            refreshedDayKey = requestedDayKey;
            nextRefreshAttemptAt = 0f;
            RefreshView();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DailyLoginBonus] Could not refresh attendance: {exception.Message}", this);
            nextRefreshAttemptAt = Time.unscaledTime + 30f;
        }
        finally
        {
            refreshInProgress = false;
        }
    }

    async void OnRewardClicked(int day)
    {
        if (claimInProgress || rewards == null || day < 1 || day > rewards.Length)
        {
            return;
        }

        DailyReward reward = rewards[day - 1];
        if (reward.item == null || reward.count <= 0)
        {
            Debug.LogWarning($"[DailyLoginBonus] Day {day} reward is not configured.", this);
            return;
        }

        if (BackendSession.State == BackendSessionState.Ready && !HasValidServerState(state))
        {
            ToastMessage.Instance?.Show(
                ToastMessageMenu.DailyLoginClaimFailed, ToastMessageColorType.Red);
            return;
        }

        if (state == null || !state.claimable || state.nextDay != day)
        {
            itemRewardPopup?.Open(reward.item);
            return;
        }

        claimInProgress = true;
        UiAudioTicket audioTicket = UiAudioFeedback.Begin();
        stateRevision++;
        try
        {
            if (BackendSession.State == BackendSessionState.Ready)
            {
                RemoteDailyLoginClaimResponse result = await RemoteEconomyCoordinator.GetOrCreate()
                    .ClaimDailyLoginAsync();
                if (result.rewardItemId != reward.item.ItemId || result.rewardCount != reward.count
                    || result.claimedDay != day)
                {
                    throw new InvalidOperationException("Daily login reward catalog differs from the server.");
                }

                state = result.snapshot.dailyLogin;
            }
            else if (BackendSession.State == BackendSessionState.Bypassed)
            {
                if (localGrantService == null || !localGrantService.TryGrant(
                        new[] { new RewardItemStack(reward.item, reward.count) }))
                {
                    throw new InvalidOperationException("The local daily reward could not be granted.");
                }

                LocalState local = ReadLocalState();
                local.nextDay = day % 7 + 1;
                local.lastClaimDayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
                PlayerPrefs.SetString(LocalStateKey, JsonUtility.ToJson(local));
                PlayerPrefs.Save();
                state = LoadLocalState();
            }
            else
            {
                throw new InvalidOperationException("Daily login requires an active player session.");
            }

            if (this == null)
            {
                return;
            }

            AdoptRewardNotificationState(state);
            RefreshView();
            shopBoxManager?.ShowStageRewardBoxRewards(
                new[] { new RewardItemStack(reward.item, reward.count) }, audioTicket);
            gameObject.SetActive(false);
        }
        catch (RemotePlayerApiException exception)
        {
            Debug.LogWarning($"[DailyLoginBonus] Claim rejected: {exception.ErrorCode}", this);
            if (ServerNoticePolicy.BodyKey(exception, true) == "system.notice.conflict")
                BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            if (ServerNoticePolicy.BodyKey(exception, true) != "system.notice.pending")
                ToastMessage.Instance?.Show(
                    ToastMessageMenu.DailyLoginClaimFailed, ToastMessageColorType.Red);
            if (BackendSession.State == BackendSessionState.Ready && lifetime != null)
            {
                await RefreshServerStateAsync(lifetime.Token);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DailyLoginBonus] Claim failed: {exception.Message}", this);
            if (ServerNoticePolicy.BodyKey(exception, true) != "system.notice.pending")
                ToastMessage.Instance?.Show(
                    ToastMessageMenu.DailyLoginClaimFailed, ToastMessageColorType.Red);
        }
        finally
        {
            claimInProgress = false;
        }
    }

    void HandleLocaleChanged(Locale locale) => RefreshView();

    internal static string GetDayLabel(int day)
    {
        string format = "DAY {0}";
        try
        {
            var entry = LocalizationSettings.StringDatabase.GetTableEntry("ButtomUI", "daily.day");
            if (!string.IsNullOrWhiteSpace(entry.Entry?.LocalizedValue)) format = entry.Entry.LocalizedValue;
        }
        catch (Exception) { }
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, format, day);
    }

    void RefreshView()
    {
        int nextDay = Mathf.Clamp(state?.nextDay ?? 1, 1, 7);
        bool canClaim = state?.claimable == true;
        bool completedCycle = nextDay == 1
            && !canClaim
            && string.Equals(state?.lastClaimDayKey, state?.serverDayKey, StringComparison.Ordinal)
            && !string.IsNullOrEmpty(state?.lastClaimDayKey);
        if (rewards == null || rewards.Length != 7 || lists == null || lists.Length != 6)
        {
            return;
        }

        for (int index = 0; index < lists.Length; index++)
        {
            DailyLoginBonus_List list = lists[index];
            if (list == null)
            {
                continue;
            }

            int day = index + 1;
            bool claimed = completedCycle || day < nextDay;
            bool focused = canClaim && day == nextDay;
            DailyReward reward = rewards[index];
            TMP_Text dayLabel = list.transform.Find("Text_Day")?.GetComponent<TMP_Text>();
            if (dayLabel != null)
            {
                dayLabel.text = GetDayLabel(day);
                dayLabel.color = claimed ? ClaimedDayTextColor : UnclaimedDayTextColor;
            }
            Color statusColor = claimed ? list.checkedColor : list.unCheckedColor;
            if (list.itemicon != null)
            {
                if (reward.item != null)
                {
                    list.itemicon.sprite = reward.item.DailyBonusIcon;
                }

                list.itemicon.SetNativeSize();

                Color iconColor = list.itemicon.color;
                iconColor.a = claimed ? 0.7f : 1f;
                list.itemicon.color = iconColor;
            }
            if (list.text_num != null)
            {
                list.text_num.text = CountText(reward);
                Color countColor = list.text_num.color;
                countColor.a = claimed ? ClaimedCountAlpha : 1f;
                list.text_num.color = countColor;
            }
            if (list.icon_check != null)
            {
                list.icon_check.gameObject.SetActive(claimed);
            }
            if (list.bg != null)
            {
                list.bg.color = statusColor;
            }
            if (list.dividerline != null)
            {
                list.dividerline.color = claimed ? ClaimedDividerColor : UnclaimedDividerColor;
            }
            if (list.focus != null)
            {
                SetFocus(list.focus.transform, focused);
                list.focus.SetActive(focused);
            }
            else
            {
                SetFocus(list.transform, focused);
            }
        }

        bool seventhClaimed = completedCycle;
        TMP_Text seventhDayLabel = lastDayBonus_Root?.Find("Text_Day")?.GetComponent<TMP_Text>();
        if (seventhDayLabel != null)
        {
            seventhDayLabel.text = GetDayLabel(7);
            seventhDayLabel.color = seventhClaimed ? ClaimedDayTextColor : UnclaimedDayTextColor;
        }
        if (lastDayBonus_Icon != null && rewards[6].item != null)
        {
            lastDayBonus_Icon.sprite = rewards[6].item.DailyBonusIcon;
            Color iconColor = lastDayBonus_Icon.color;
            iconColor.a = seventhClaimed ? 0.7f : 1f;
            lastDayBonus_Icon.color = iconColor;
        }
        if (lastDayBonus_count != null)
        {
            lastDayBonus_count.text = CountText(rewards[6]);
            Color countColor = lastDayBonus_count.color;
            countColor.a = seventhClaimed ? ClaimedCountAlpha : 1f;
            lastDayBonus_count.color = countColor;
        }
        if (lastDayBonus_CheckIcon != null)
        {
            lastDayBonus_CheckIcon.gameObject.SetActive(seventhClaimed);
        }
        if (lastDayBonus_Bg != null && lists[0] != null)
        {
            lastDayBonus_Bg.color = seventhClaimed
                ? lists[0].checkedColor : lists[0].unCheckedColor;
        }
        SetFocus(lastDayBonus_Root, canClaim && nextDay == 7);
    }

    static void SetFocus(Transform root, bool focused)
    {
        if (root == null)
        {
            return;
        }

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child == root)
            {
                continue;
            }

            switch (child.name)
            {
                case "Focus":
                case "FocusGlow":
                case "FocusTop":
                case "FocusBorder":
                    child.gameObject.SetActive(focused);
                    break;
            }
        }
    }

    static string CountText(DailyReward reward)
    {
        return reward.item != null && (reward.item.ItemType == RewardItemType.Gold
            || reward.item.ItemType == RewardItemType.Gem)
            ? reward.count.ToString("N0", ProjectSLocalization.CultureFor())
            : $"x{reward.count}";
    }

    static bool HasValidServerState(RemoteDailyLoginState value)
    {
        return value != null && value.nextDay >= 1 && value.nextDay <= 7
            && !string.IsNullOrWhiteSpace(value.serverDayKey);
    }

    static LocalState ReadLocalState()
    {
        string json = PlayerPrefs.GetString(LocalStateKey, string.Empty);
        LocalState saved = string.IsNullOrWhiteSpace(json)
            ? new LocalState()
            : JsonUtility.FromJson<LocalState>(json) ?? new LocalState();
        saved.nextDay = Mathf.Clamp(saved.nextDay, 1, 7);
        return saved;
    }

    static RemoteDailyLoginState LoadLocalState()
    {
        LocalState saved = ReadLocalState();
        string today = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        return new RemoteDailyLoginState
        {
            nextDay = saved.nextDay,
            lastClaimDayKey = saved.lastClaimDayKey,
            serverDayKey = today,
            claimable = string.CompareOrdinal(saved.lastClaimDayKey, today) < 0
        };
    }

    void CacheReferences()
    {
        itemRewardPopup ??= FindFirstObjectByType<ItemReward_Popup>(FindObjectsInactive.Include);
        shopBoxManager ??= FindFirstObjectByType<ShopBoxManager>(FindObjectsInactive.Include);
        localGrantService ??= FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
    }
}
