using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class MailUI : MonoBehaviour
{
    const string StringTable = "ToastMessage";
    public MailList mailList;
    public Transform mailListRoot;

    // Also notify the lobby badge when a claim succeeds, before a subsequent
    // list refresh (which can fail or be cancelled when the popup closes).
    public event Action<RemoteMailListResponse> MailsChanged;

    MailRewardCatalog rewardCatalog;
    RemoteMail[] mails = Array.Empty<RemoteMail>();
    MailList[] rows = Array.Empty<MailList>();
    TMP_Text statusText;
    string statusKey;
    string statusFallback;
    Button claimAllButton;
    TMP_Text claimAllLabel;
    TMP_Text rewardSummary;
    int loadRevision;
    CancellationTokenSource lifetime;
    bool claiming;
    bool deleting;
    long loadedServerNow;
    float loadedAt;
    long lastCountdownSecond = long.MinValue;
    LocalizedFontManager localizedFontManager;

    ItemReward_Popup itemRewardPopup;

    public static string SelectedLanguage => LocalizationSettings.SelectedLocale?.Identifier.Code ?? "ko";

    public static Sprite RewardIcon(RewardItemData reward)
    {
        if (reward == null) return null;
        if (reward.Icon != null) return reward.Icon;
        RuneData rune = reward.RuneData;
        if (rune == null) return null;
        return rune.Icon_128 ?? rune.Icon_Ori ?? rune.Icon_64 ?? rune.Icon_256 ?? rune.Icon_512;
    }

    public static string Localized(string key, string fallback)
    {
        try
        {
            string result = LocalizationSettings.StringDatabase.GetLocalizedString(StringTable, key);
            return string.IsNullOrWhiteSpace(result) || result == key ? fallback : result;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    void Awake()
    {
        localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        rewardCatalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        if (mailListRoot != null)
        {
            for (int index = mailListRoot.childCount - 1; index >= 0; index--)
            {
                GameObject sample = mailListRoot.GetChild(index).gameObject;
                sample.SetActive(false);
                Destroy(sample);
            }
        }
        Button[] buttons = transform.parent != null
            ? transform.parent.GetComponentsInChildren<Button>(true)
            : GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button.name != "Button_ClaimAll") continue;
            claimAllButton = button;
            claimAllLabel = button.GetComponentInChildren<TMP_Text>(true);
            claimAllButton.onClick.AddListener(() => _ = ClaimAllAsync());
            break;
        }
    }

    public void OpenMailbox()
    {
        gameObject.SetActive(true);
    }

    void OnEnable()
    {
        lifetime = new CancellationTokenSource();
        RewardNotificationService.Instance?.MailboxOpened();
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        BackendSession.StateChanged += OnSessionChanged;
        RefreshLabels();
        OnSessionChanged(BackendSession.State);
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        BackendSession.StateChanged -= OnSessionChanged;
        loadRevision++;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
        if (rewardSummary != null) rewardSummary.gameObject.SetActive(false);
    }

    void Update()
    {
        if (rows.Length == 0) return;
        long serverNow = ServerNow();
        if (serverNow == lastCountdownSecond) return;
        lastCountdownSecond = serverNow;
        foreach (MailList row in rows)
            if (row != null) row.RefreshRemaining(serverNow);
        RefreshClaimAll();
    }

    void OnSessionChanged(BackendSessionState state)
    {
        if (!isActiveAndEnabled) return;
        loadRevision++;
        if (state == BackendSessionState.Ready)
        {
            _ = RefreshAsync(lifetime.Token);
        }
        else
        {
            ShowStatus("mail.online_required", "Connect to the server to view mail.");
            RefreshClaimAll();
        }
    }

    void OnLocaleChanged(Locale locale)
    {
        RefreshLabels();
        if (statusText != null && statusText.gameObject.activeSelf)
            statusText.text = Localized(statusKey, statusFallback);
        foreach (MailList row in rows)
            if (row != null) row.RefreshLocale(ServerNow());
    }

    void RefreshLabels()
    {
        if (claimAllLabel != null) claimAllLabel.text = Localized("mail.claim_all", "Claim All");
    }

    long ServerNow() => loadedServerNow + (long)Mathf.Max(0, Time.realtimeSinceStartup - loadedAt);

    async Task RefreshAsync(CancellationToken token)
    {
        if (BackendSession.State != BackendSessionState.Ready) return;
        int revision = ++loadRevision;
        ShowStatus("mail.loading", "Loading mail…");
        try
        {
            RemoteMailListResponse response = await RemoteEconomyCoordinator.GetOrCreate().LoadMailAsync(token);
            if (token.IsCancellationRequested || !isActiveAndEnabled || revision != loadRevision
                || BackendSession.State != BackendSessionState.Ready) return;
            mails = response?.items ?? Array.Empty<RemoteMail>();
            loadedServerNow = response?.serverNow ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            loadedAt = Time.realtimeSinceStartup;
            NotifyMailsChanged();
            RenderRows();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (token.IsCancellationRequested || !isActiveAndEnabled) return;
            Debug.LogWarning($"[Mailbox] Loading failed: {exception}", this);
            ShowStatus("mail.load_failed", "Could not load mail. Reopen the mailbox to retry.");
        }
    }

    void RenderRows()
    {
        foreach (MailList row in rows)
            if (row != null)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
        var ordered = new List<RemoteMail>();
        foreach (RemoteMail mail in mails) if (mail != null) ordered.Add(mail);
        ordered.Sort((a, b) =>
        {
            int groupA = MailSortGroup(a), groupB = MailSortGroup(b);
            int result = groupA != groupB ? groupA.CompareTo(groupB) : a.expiresAt.CompareTo(b.expiresAt);
            return result != 0 ? result : string.CompareOrdinal(a.mailId, b.mailId);
        });
        mails = ordered.ToArray();
        rows = new MailList[mails.Length];
        if (mailList == null || mailListRoot == null)
        {
            ShowStatus("mail.load_failed", "Could not load mail.");
            return;
        }
        for (int index = 0; index < mails.Length; index++)
        {
            RemoteMail mail = mails[index];
            MailList row = Instantiate(mailList, mailListRoot);
            row.gameObject.SetActive(false);
            RewardItemData reward = rewardCatalog != null ? rewardCatalog.Find(mail.itemId) : null;
            row.Bind(mail, reward, ServerNow(), rewardCatalog?.SkillFramePrefab,
                OnClaimClicked, OpenRewardInfo);
            ApplyMailboxFonts(row.transform);
            row.gameObject.SetActive(true);
            rows[index] = row;
        }
        if (mails.Length == 0) ShowStatus("mail.empty", "No mail yet.");
        else if (statusText != null) statusText.gameObject.SetActive(false);
        RefreshClaimAll();
    }

    void ShowStatus(string key, string fallback)
    {
        if (mailListRoot == null || mailList?.itemName == null) return;
        statusKey = key;
        statusFallback = fallback;
        if (statusText == null)
        {
            statusText = Instantiate(mailList.itemName, mailListRoot);
            statusText.gameObject.name = "Mailbox_Status";
            statusText.richText = false;
            statusText.alignment = TextAlignmentOptions.Center;
            var rect = statusText.rectTransform;
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(1, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(0, 120);
            rect.anchoredPosition = new Vector2(0, -72);
            UiTextStyle.SetRole(statusText, UiTextRole.Body).SetAlignment(TextAlignmentOptions.Midline);
            LayoutElement layout = statusText.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;
            layout.preferredHeight = 120;
            ApplyMailboxFonts(statusText.transform);
        }
        statusText.text = Localized(key, fallback);
        statusText.gameObject.SetActive(true);
    }

    void ApplyMailboxFonts(Transform root)
    {
        localizedFontManager ??= GetComponentInParent<LocalizedFontManager>();
        localizedFontManager?.ApplyFonts(root);
    }

    int MailSortGroup(RemoteMail mail) => CanClaim(mail) ? 0 : !mail.claimed ? 1 : 2;
    bool CanClaim(RemoteMail mail) => RewardAvailability.CanClaimMail(mail,
        rewardCatalog?.Find(mail?.itemId), ServerNow());

    void RefreshClaimAll()
    {
        if (claimAllButton == null) return;
        int available = 0, stored = 0;
        foreach (RemoteMail mail in mails)
        {
            if (CanClaim(mail)) available++;
            else if (RewardAvailability.IsUnclaimedMail(mail, ServerNow())) stored++;
        }
        claimAllButton.interactable = BackendSession.State == BackendSessionState.Ready
            && !claiming && !deleting && available > 0;
        RewardRedDot.Bind(claimAllButton.transform, () =>
        {
            foreach (RemoteMail mail in mails) if (CanClaim(mail)) return true;
            return false;
        }, 5);
        if (rewardSummary == null && claimAllLabel != null)
        {
            rewardSummary = Instantiate(claimAllLabel, claimAllButton.transform.parent);
            rewardSummary.name = "RewardAvailability";
            rewardSummary.raycastTarget = false;
            RectTransform source = (RectTransform)claimAllButton.transform;
            RectTransform rect = rewardSummary.rectTransform;
            rect.anchorMin = rect.anchorMax = source.anchorMin;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = source.anchoredPosition + new Vector2(0, source.rect.height * .5f + 40);
            rect.sizeDelta = new Vector2(820, 60);
            rewardSummary.alignment = TextAlignmentOptions.Center;
            UiTextStyle.SetRole(rewardSummary, UiTextRole.Label);
            ApplyMailboxFonts(rewardSummary.transform);
        }
        if (rewardSummary != null)
        {
            rewardSummary.gameObject.SetActive(mails.Length > 0 && isActiveAndEnabled);
            rewardSummary.text = RewardNotificationText.Get("available", available)
                + (stored > 0 ? " · " + RewardNotificationText.Get("stored", stored) : "");
        }
    }

    void OnClaimClicked(RemoteMail mail) => _ = ClaimAsync(mail);

    async Task ClaimAsync(RemoteMail mail)
    {
        if (claiming || deleting || !CanClaim(mail)) return;
        CancellationToken token = lifetime?.Token ?? CancellationToken.None;
        claiming = true;
        RefreshClaimAll();
        RewardItemStack reward = default;
        try
        {
            reward = await ClaimOneAsync(mail, token);
            await RefreshAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Mailbox] Claim failed: {exception}", this);
            if (ServerNoticePolicy.BodyKey(exception, true) == "system.notice.conflict")
                BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            if (isActiveAndEnabled)
            {
                ShowStatus("mail.claim_failed", "Could not claim this mail. Please try again.");
                if (statusText != null && ServerNoticePolicy.BodyKey(exception, true) == "system.notice.pending")
                    statusText.text = SystemUiCopy.Get("system.notice.pending");
            }
        }
        finally
        {
            if (reward.IsValid && !token.IsCancellationRequested)
                await ShowClaimedRewardsAsync(new[] { reward }, token);
            claiming = false;
            if (isActiveAndEnabled)
            {
                foreach (MailList row in rows)
                    if (row != null && row.Mail == mail) row.SetBusy(false, ServerNow());
                RefreshClaimAll();
            }
        }
    }

    async Task ClaimAllAsync()
    {
        if (claiming || deleting || BackendSession.State != BackendSessionState.Ready) return;
        CancellationToken token = lifetime?.Token ?? CancellationToken.None;
        claiming = true;
        RefreshClaimAll();
        List<RewardItemStack> claimedRewards = new();
        try
        {
            List<string> ids = new();
            foreach (RemoteMail mail in mails)
                if (CanClaim(mail)) ids.Add(mail.mailId);
            if (ids.Count == 0) return;
            loadRevision++;
            foreach (MailList row in rows)
                if (row != null) row.SetBusy(true, ServerNow());
            RemotePlayerSnapshotSaveResponse response = await RemoteEconomyCoordinator.GetOrCreate()
                .ClaimAllMailAsync(ids.ToArray(), token);
            if (token.IsCancellationRequested || !isActiveAndEnabled) return;
            loadedServerNow = response.serverNow;
            loadedAt = Time.realtimeSinceStartup;
            HashSet<string> claimed = new(response.claimedMailIds, StringComparer.Ordinal);
            foreach (RemoteMail mail in mails)
                if (mail != null && !mail.claimed && claimed.Contains(mail.mailId))
                {
                    mail.claimed = true;
                    RewardItemStack reward = new(rewardCatalog?.Find(mail.itemId), mail.quantity);
                    if (reward.IsValid) claimedRewards.Add(reward);
                }
            foreach (RemoteMailClaimFailure failure in response.skippedMails)
                RewardNotificationService.Instance?.RecordMailFailure(failure.mailId, failure.error);
            NotifyMailsChanged();
            // The batch response already contains all outcomes and the final
            // economy. Update the existing list without another GET /mail.
            RenderRows();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Mailbox] Claim all stopped: {exception}", this);
            if (ServerNoticePolicy.BodyKey(exception, true) == "system.notice.conflict")
                BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            if (isActiveAndEnabled)
            {
                ShowStatus("mail.claim_failed", "Could not claim this mail. Please try again.");
                if (statusText != null && ServerNoticePolicy.BodyKey(exception, true) == "system.notice.pending")
                    statusText.text = SystemUiCopy.Get("system.notice.pending");
            }
        }
        finally
        {
            if (claimedRewards.Count > 0 && !token.IsCancellationRequested)
                await ShowClaimedRewardsAsync(claimedRewards, token);
            claiming = false;
            if (isActiveAndEnabled)
            {
                foreach (MailList row in rows)
                    if (row != null) row.SetBusy(false, ServerNow());
                RefreshClaimAll();
            }
        }
    }

    async Task<RewardItemStack> ClaimOneAsync(RemoteMail mail, CancellationToken token)
    {
        RewardItemData reward = rewardCatalog?.Find(mail.itemId);
        foreach (MailList row in rows)
            if (row != null && row.Mail == mail) row.SetBusy(true, ServerNow());
        try { await RemoteEconomyCoordinator.GetOrCreate().ClaimMailAsync(mail.mailId, token); }
        catch (RemotePlayerApiException exception)
        {
            RewardNotificationService.Instance?.RecordMailFailure(mail.mailId, exception.ErrorCode);
            throw;
        }
        mail.claimed = true;
        NotifyMailsChanged();
        foreach (MailList row in rows)
            if (row != null && row.Mail == mail) row.SetBusy(false, ServerNow());
        return new RewardItemStack(reward, mail.quantity);
    }

    async Task ShowClaimedRewardsAsync(IReadOnlyList<RewardItemStack> rewards, CancellationToken token)
    {
        UiAudioTicket audioTicket = UiAudioFeedback.Begin();
        try
        {
            await PlayLoading.WaitUntilHiddenAsync(token);
            if (token.IsCancellationRequested || !isActiveAndEnabled) return;
            Transform target = transform.parent?.Find("Reward_Open");
            if (target == null)
            {
                Debug.LogWarning("[Mailbox] Reward_Open was not found beside Popup_Mailbox_List.", this);
                return;
            }
            MailRewardOpenView view = target.GetComponent<MailRewardOpenView>()
                ?? target.gameObject.AddComponent<MailRewardOpenView>();
            view.Show(rewards, rewardCatalog?.RewardItemFramePrefab, audioTicket: audioTicket);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Mailbox] Reward_Open could not be shown: {exception}", this);
        }
    }

    public void DeleteClaimedMails() => _ = DeleteClaimedMailsAsync();

    async Task DeleteClaimedMailsAsync()
    {
        if (claiming || deleting || BackendSession.State != BackendSessionState.Ready) return;
        List<string> ids = new();
        foreach (RemoteMail mail in mails)
            if (mail != null && mail.claimed) ids.Add(mail.mailId);
        if (ids.Count == 0) return;

        CancellationToken token = lifetime?.Token ?? CancellationToken.None;
        deleting = true;
        RefreshClaimAll();
        try
        {
            RemoteMailDismissResponse response = await RemoteEconomyCoordinator.GetOrCreate()
                .DismissClaimedMailAsync(ids.ToArray(), token);
            if (response?.dismissedMailIds == null)
                throw new InvalidOperationException("The mail dismissal response is incomplete.");
            if (token.IsCancellationRequested || !isActiveAndEnabled) return;
            HashSet<string> dismissed = new(response.dismissedMailIds);
            List<RemoteMail> remaining = new();
            foreach (RemoteMail mail in mails)
                if (mail != null && !dismissed.Contains(mail.mailId)) remaining.Add(mail);
            mails = remaining.ToArray();
            NotifyMailsChanged();
            RenderRows();
            await RefreshAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Mailbox] Deleting claimed mail failed: {exception}", this);
            if (isActiveAndEnabled)
                ShowStatus("mail.delete_failed", "Could not delete claimed mail. Please try again.");
        }
        finally
        {
            deleting = false;
            if (isActiveAndEnabled) RefreshClaimAll();
        }
    }

    void NotifyMailsChanged() => MailsChanged?.Invoke(new RemoteMailListResponse
    {
        items = mails,
        serverNow = ServerNow()
    });

    void OpenRewardInfo(RewardItemData reward)
    {
        if (reward == null) return;
        itemRewardPopup ??= FindFirstObjectByType<ItemReward_Popup>(FindObjectsInactive.Include);
        if (itemRewardPopup == null)
        {
            Debug.LogWarning("[Mailbox] ItemReward_Popup was not found.", this);
            return;
        }
        itemRewardPopup.Open(reward);
        itemRewardPopup.transform.SetAsLastSibling();
    }

}
