using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DailyLoginBonus : MonoBehaviour
{
    const string LocalStateKey = "project_s.daily_login.v1";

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

    RemoteDailyLoginState state;
    CancellationTokenSource lifetime;
    bool claimInProgress;
    bool refreshInProgress;
    string refreshedDayKey;
    float nextRefreshAttemptAt;

    void Awake()
    {
        BindButtons();
        CacheReferences();
    }

    void OnEnable()
    {
        lifetime = new CancellationTokenSource();
        CacheReferences();
        BackendSession.StateChanged += HandleSessionStateChanged;
        HandleSessionStateChanged(BackendSession.State);
    }

    void OnDisable()
    {
        BackendSession.StateChanged -= HandleSessionStateChanged;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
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

        refreshedDayKey = null;
        nextRefreshAttemptAt = 0f;
        if (sessionState == BackendSessionState.Ready)
        {
            RemoteDailyLoginState snapshotState = RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot?.dailyLogin
                ?? BackendSession.EconomySnapshot?.dailyLogin;
            state = HasValidServerState(snapshotState) ? snapshotState : null;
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
        string requestedDayKey = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        try
        {
            RemoteDailyLoginState latest = await RemoteEconomyCoordinator.GetOrCreate()
                .LoadDailyLoginStateAsync(token);
            if (token.IsCancellationRequested || this == null)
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

            RefreshView();
            shopBoxManager?.ShowStageRewardBoxRewards(
                new[] { new RewardItemStack(reward.item, reward.count) });
            gameObject.SetActive(false);
        }
        catch (RemotePlayerApiException exception)
        {
            Debug.LogWarning($"[DailyLoginBonus] Claim rejected: {exception.ErrorCode}", this);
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
            ToastMessage.Instance?.Show(
                ToastMessageMenu.DailyLoginClaimFailed, ToastMessageColorType.Red);
        }
        finally
        {
            claimInProgress = false;
        }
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
                dayLabel.text = $"DAY {day}";
            }
            Color statusColor = claimed ? list.checkedColor : list.unCheckedColor;
            if (list.itemicon != null)
            {
                if (reward.item != null)
                {
                    list.itemicon.sprite = reward.item.Icon;
                }

                Color iconColor = list.itemicon.color;
                iconColor.a = claimed ? 0.7f : 1f;
                list.itemicon.color = iconColor;
            }
            if (list.text_num != null)
            {
                list.text_num.text = CountText(reward);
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
                list.dividerline.color = statusColor;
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
        if (lastDayBonus_Icon != null && rewards[6].item != null)
        {
            lastDayBonus_Icon.sprite = rewards[6].item.Icon;
            Color iconColor = lastDayBonus_Icon.color;
            iconColor.a = seventhClaimed ? 0.7f : 1f;
            lastDayBonus_Icon.color = iconColor;
        }
        if (lastDayBonus_count != null)
        {
            lastDayBonus_count.text = CountText(rewards[6]);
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
            ? reward.count.ToString("N0")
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
