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

    MailRewardCatalog rewardCatalog;
    RemoteMail[] mails = Array.Empty<RemoteMail>();
    MailList[] rows = Array.Empty<MailList>();
    TMP_Text statusText;
    string statusKey;
    string statusFallback;
    Button claimAllButton;
    TMP_Text claimAllLabel;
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
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        BackendSession.StateChanged += OnSessionChanged;
        RefreshLabels();
        OnSessionChanged(BackendSession.State);
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        BackendSession.StateChanged -= OnSessionChanged;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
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
        ShowStatus("mail.loading", "Loading mail…");
        try
        {
            RemoteMailListResponse response = await RemoteEconomyCoordinator.GetOrCreate().LoadMailAsync(token);
            if (token.IsCancellationRequested || !isActiveAndEnabled) return;
            mails = response?.items ?? Array.Empty<RemoteMail>();
            loadedServerNow = response?.serverNow ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            loadedAt = Time.realtimeSinceStartup;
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
            UiTextStyle.SetRole(statusText, UiTextRole.Body);
            statusText.alignment = TextAlignmentOptions.Center;
            LayoutElement layout = statusText.gameObject.AddComponent<LayoutElement>();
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

    void RefreshClaimAll()
    {
        if (claimAllButton == null) return;
        bool hasAvailable = false;
        foreach (RemoteMail mail in mails)
        {
            if (mail != null && !mail.claimed && mail.expiresAt > ServerNow()
                && rewardCatalog != null && rewardCatalog.Find(mail.itemId) != null)
            {
                hasAvailable = true;
                break;
            }
        }
        claimAllButton.interactable = BackendSession.State == BackendSessionState.Ready
            && !claiming && !deleting && hasAvailable;
    }

    void OnClaimClicked(RemoteMail mail) => _ = ClaimAsync(mail);

    async Task ClaimAsync(RemoteMail mail)
    {
        if (claiming || deleting || mail == null || mail.claimed) return;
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
            if (isActiveAndEnabled)
                ShowStatus("mail.claim_failed", "Could not claim this mail. Please try again.");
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
            foreach (RemoteMail mail in mails)
            {
                if (mail == null || mail.claimed || mail.expiresAt <= ServerNow()
                    || rewardCatalog?.Find(mail.itemId) == null) continue;
                RewardItemStack reward = await ClaimOneAsync(mail, token);
                if (reward.IsValid) claimedRewards.Add(reward);
            }
            await RefreshAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Mailbox] Claim all stopped: {exception}", this);
            if (isActiveAndEnabled)
            {
                await RefreshAsync(token);
                ShowStatus("mail.claim_failed", "Could not claim this mail. Please try again.");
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
        await RemoteEconomyCoordinator.GetOrCreate().ClaimMailAsync(mail.mailId, token);
        mail.claimed = true;
        foreach (MailList row in rows)
            if (row != null && row.Mail == mail) row.SetBusy(false, ServerNow());
        return new RewardItemStack(reward, mail.quantity);
    }

    async Task ShowClaimedRewardsAsync(IReadOnlyList<RewardItemStack> rewards, CancellationToken token)
    {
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
            view.Show(rewards, rewardCatalog?.RewardItemFramePrefab);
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
