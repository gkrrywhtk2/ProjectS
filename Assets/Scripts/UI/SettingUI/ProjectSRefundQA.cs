#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
using System;
using System.Runtime.InteropServices;
using AOT;
using UnityEngine;

/// <summary>
/// Isolated internal TestFlight entry point. This code is not present in the
/// App Store candidate or normal Android/iOS players. The native side asks
/// Apple to display its own refund sheet; it never mutates the game wallet.
/// </summary>
internal static class ProjectSRefundQA
{
    const string TestScheme = "shootshoothero-refund-qa";
    const string ProductionBundle = "com.komopirates.shootshoothero";
    delegate void Result(int status);
    static readonly Result Callback = OnNativeResult;
    static bool subscribed;
    static bool pendingLink;
    static bool busy;
    static bool invalidated;
    static Guid activePlayer;

    [DllImport("__Internal")] static extern void ProjectSRefundQAOpen(string playerId, Result callback);
    [DllImport("__Internal")] static extern void ProjectSRefundQAShowStatus(int status);
    [DllImport("__Internal")] static extern void ProjectSRefundQAInvalidate();

    internal static bool IsBusy => busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        if (subscribed)
        {
            Application.deepLinkActivated -= OnDeepLink;
            BackendSession.StateChanged -= OnSessionChanged;
        }
        subscribed = false;
        pendingLink = false;
        busy = false;
        invalidated = false;
        activePlayer = Guid.Empty;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Initialize()
    {
        if (subscribed) return;
        subscribed = true;
        Application.deepLinkActivated += OnDeepLink;
        BackendSession.StateChanged += OnSessionChanged;
        // Cold-start URLs may arrive before the game account is available.
        if (IsRefundLink(Application.absoluteURL)) pendingLink = true;
        TryOpenPendingLink();
    }

    static bool IsRefundLink(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
        return string.Equals(uri.Scheme, TestScheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(uri.Host, "open", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(uri.AbsolutePath) || uri.AbsolutePath == "/")
            && string.IsNullOrEmpty(uri.UserInfo) && uri.IsDefaultPort
            && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
    }

    static void OnDeepLink(string value)
    {
        if (!IsRefundLink(value) || busy || pendingLink) return;
        pendingLink = true;
        TryOpenPendingLink();
    }

    static void OnSessionChanged(BackendSessionState state)
    {
        if (busy && (state != BackendSessionState.Ready
            || !Guid.TryParse(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, out var current)
            || current != activePlayer))
        {
            invalidated = true;
            ProjectSRefundQAInvalidate();
        }
        if (state == BackendSessionState.Ready) TryOpenPendingLink();
    }

    static void TryOpenPendingLink()
    {
        if (!pendingLink || busy || BackendSession.State != BackendSessionState.Ready) return;
        pendingLink = false;
        OpenFromButton();
    }

    internal static void OpenFromButton()
    {
        if (busy) { ProjectSRefundQAShowStatus(4); return; }
        if (Application.identifier != ProductionBundle
            || ProjectSBackendSettings.LoadFromResources()?.Environment != "live"
            || BackendSession.State != BackendSessionState.Ready)
        {
            ProjectSRefundQAShowStatus(10);
            return;
        }
        if (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLiveSandbox != true)
        {
            ProjectSRefundQAShowStatus(11);
            return;
        }
        if (!Guid.TryParse(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, out var player)
            || player == Guid.Empty)
        {
            ProjectSRefundQAShowStatus(12);
            return;
        }
        if (GuestLoginSession.IsChangingAccount || PlayerAccountReset.IsBlocking
            || AppleSandboxPurchaseService.Existing?.BlocksAccountChanges == true)
        {
            ProjectSRefundQAShowStatus(13);
            return;
        }
        activePlayer = player;
        invalidated = false;
        busy = true;
        AppleSandboxPurchaseService.Existing?.NotifyRefundQaBusyChanged();
        try { ProjectSRefundQAOpen(player.ToString("D"), Callback); }
        catch (Exception error)
        {
            busy = false;
            activePlayer = Guid.Empty;
            AppleSandboxPurchaseService.Existing?.NotifyRefundQaBusyChanged();
            Debug.LogWarning("[RefundQA] Native request could not start: " + error.GetType().Name);
            ProjectSRefundQAShowStatus(3);
        }
    }

    // Native code guarantees a single callback on the iOS main queue, so the
    // Unity session state is read on Unity's main thread and the delegate stays
    // rooted for the entire native call.
    [MonoPInvokeCallback(typeof(Result))]
    static void OnNativeResult(int status)
    {
        if (!busy) return;
        bool accountChanged = invalidated || BackendSession.State != BackendSessionState.Ready
            || !Guid.TryParse(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, out var player)
            || player != activePlayer;
        busy = false;
        invalidated = false;
        activePlayer = Guid.Empty;
        AppleSandboxPurchaseService.Existing?.NotifyRefundQaBusyChanged();
        // status 0 means submitted to Apple, not an approved refund.
        ProjectSRefundQAShowStatus(accountChanged ? 13 : status);
    }
}
#endif
