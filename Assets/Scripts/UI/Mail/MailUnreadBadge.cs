using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

/// <summary>
/// The mailbox currently treats an unclaimed, unexpired reward as unread.
/// Attach to the mailbox button, not the badge that is hidden at zero.
/// </summary>
public sealed class MailUnreadBadge : MonoBehaviour
{
    [SerializeField] MailUI mailbox;
    [SerializeField] GameObject badgeRoot;
    [SerializeField] TMP_Text countText;
    [SerializeField, Min(10)] float refreshIntervalSeconds = 60;

    RemotePlayerDataStore store;
    RemoteMail[] mails = Array.Empty<RemoteMail>();
    CancellationTokenSource refreshCancellation;
    long loadedServerNow;
    double loadedAt, nextRefreshAt, nextCountAt;
    int snapshotVersion;
    bool paused;

    void OnEnable()
    {
        if (mailbox != null) mailbox.MailsChanged += HandleMailsChanged;
        BackendSession.StateChanged += OnSessionChanged;
        OnSessionChanged(BackendSession.State);
    }

    void OnDisable()
    {
        if (mailbox != null) mailbox.MailsChanged -= HandleMailsChanged;
        BackendSession.StateChanged -= OnSessionChanged;
        CancelRefresh();
    }

    void OnSessionChanged(BackendSessionState state)
    {
        CancelRefresh();
        store = null;
        mails = Array.Empty<RemoteMail>();
        snapshotVersion++;
        ShowCount(0);
        if (state == BackendSessionState.Ready) RequestRefresh();
    }

    void Update()
    {
        if (paused || BackendSession.State != BackendSessionState.Ready) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextCountAt)
        {
            nextCountAt = now + 1;
            RefreshCount();
        }
        if (now >= nextRefreshAt) RequestRefresh();
    }

    void OnApplicationPause(bool isPaused)
    {
        paused = isPaused;
        if (paused) CancelRefresh();
        else RequestRefresh();
    }

    void OnApplicationFocus(bool focused)
    {
        if (focused) RequestRefresh();
    }

    void RequestRefresh()
    {
        if (!isActiveAndEnabled || paused || refreshCancellation != null
            || BackendSession.State != BackendSessionState.Ready) return;
        nextRefreshAt = Time.realtimeSinceStartupAsDouble + Math.Max(10, refreshIntervalSeconds);
        refreshCancellation = new CancellationTokenSource();
        _ = RefreshAsync(refreshCancellation, snapshotVersion);
    }

    async Task RefreshAsync(CancellationTokenSource request, int version)
    {
        CancellationToken token = request.Token;
        try
        {
            store ??= new RemotePlayerDataStore(ProjectSBackendSettings.LoadFromResources());
            // This is a read-only fetch: do not retry a pending reward claim or
            // show a blocking loading overlay just to update a notification.
            RemoteMailListResponse response = await store.LoadMailAsync(token, showLoading: false);
            if (token.IsCancellationRequested || !isActiveAndEnabled
                || BackendSession.State != BackendSessionState.Ready || version != snapshotVersion) return;
            SetSnapshot(response);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (!token.IsCancellationRequested)
                Debug.LogWarning($"[Mailbox Badge] Refresh failed; retaining the last known count. {exception.Message}", this);
        }
        finally
        {
            if (ReferenceEquals(refreshCancellation, request)) refreshCancellation = null;
            request.Dispose();
        }
    }

    void CancelRefresh()
    {
        // RefreshAsync owns disposal, so an in-flight transport can still use its token.
        refreshCancellation?.Cancel();
        refreshCancellation = null;
    }

    void HandleMailsChanged(RemoteMailListResponse response)
    {
        CancelRefresh();
        SetSnapshot(response);
        nextRefreshAt = Time.realtimeSinceStartupAsDouble + Math.Max(10, refreshIntervalSeconds);
    }

    void SetSnapshot(RemoteMailListResponse response)
    {
        if (response?.items == null) throw new InvalidOperationException("The mailbox response is incomplete.");
        mails = response.items;
        loadedServerNow = response.serverNow > 0 ? response.serverNow : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        loadedAt = Time.realtimeSinceStartupAsDouble;
        snapshotVersion++;
        RefreshCount();
    }

    void RefreshCount()
    {
        long serverNow = loadedServerNow + (long)Math.Max(0, Time.realtimeSinceStartupAsDouble - loadedAt);
        ShowCount(CountUnread(mails, serverNow));
    }

    public static int CountUnread(IEnumerable<RemoteMail> items, long serverNow)
    {
        int count = 0;
        if (items != null)
            foreach (RemoteMail mail in items)
                if (mail != null && !mail.claimed && mail.expiresAt > serverNow) count++;
        return count;
    }

    void ShowCount(int count)
    {
        if (countText != null) countText.text = count.ToString(CultureInfo.InvariantCulture);
        if (badgeRoot != null) badgeRoot.SetActive(count > 0);
    }
}
