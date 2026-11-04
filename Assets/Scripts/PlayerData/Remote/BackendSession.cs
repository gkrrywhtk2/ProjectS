using System;
using UnityEngine;

public enum BackendSessionState
{
    NotStarted,
    Connecting,
    Ready,
    UpdateRequired,
    Maintenance,
    ReadOnly,
    ServiceUnavailable,
    Failed,
    Bypassed
}

/// <summary>
/// Process-lifetime result of the entry handshake. Gameplay code can depend on
/// <see cref="CanEnterGameplay"/> rather than repeating its own bootstrap call.
/// It is reset at every app launch, including when domain reload is disabled in
/// the Unity Editor.
/// </summary>
public static class BackendSession
{
    static BackendSessionState state;
    static RemoteGuestBootstrapResult handshakeResult;
    static string lastFailureMessage;
    static RemoteServiceControl serviceControl;

    public static BackendSessionState State => state;
    public static RemoteGuestBootstrapResult HandshakeResult => handshakeResult;
    public static string LastFailureMessage => lastFailureMessage;
    public static RemoteServiceControl ServiceControl => serviceControl;
    public static bool UsesServerOnlyStorage => state == BackendSessionState.Ready
        && string.Equals(
            handshakeResult?.Bootstrap?.state?.storageMode,
            RemotePlayerState.ServerOnlyStorageMode,
            StringComparison.Ordinal);
    public static bool IsFreshServerPlayer => UsesServerOnlyStorage
        && handshakeResult?.Bootstrap?.created == true;
    public static RemoteEconomySnapshotResponse EconomySnapshot => handshakeResult?.EconomySnapshot;
    public static BossRankingCache BossRankings { get; } = new();
    public static bool CanEnterGameplay => state == BackendSessionState.Ready
        || state == BackendSessionState.Bypassed;

    /// <summary>
    /// Returns the complete economy snapshot obtained during the successful
    /// entry handshake for a server-only player.  This is deliberately an
    /// in-memory hand-off: gameplay managers must project it before they ever
    /// consult a Local*DataStore.
    /// </summary>
    public static RemoteEconomySnapshotResponse GetServerOnlyEconomySnapshotOrThrow()
    {
        if (!UsesServerOnlyStorage)
        {
            throw new InvalidOperationException(
                "A server-only economy snapshot was requested outside a server-only session.");
        }

        if (handshakeResult?.EconomySnapshot == null)
        {
            throw new InvalidOperationException(
                "The server-only player session is missing its startup economy snapshot.");
        }

        return handshakeResult.EconomySnapshot;
    }

    public static event Action<BackendSessionState> StateChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetForApplicationLaunch()
    {
        state = BackendSessionState.NotStarted;
        handshakeResult = null;
        lastFailureMessage = null;
        serviceControl = null;
        StateChanged = null;
        BossRankings.Clear();
    }

    internal static void MarkSignedOut()
    {
        handshakeResult = null;
        lastFailureMessage = null;
        serviceControl = null;
        TransitionTo(BackendSessionState.NotStarted);
    }

    internal static void MarkConnecting()
    {
        handshakeResult = null;
        lastFailureMessage = null;
        serviceControl = null;
        TransitionTo(BackendSessionState.Connecting);
    }

    internal static void MarkReady(RemoteGuestBootstrapResult result)
    {
        handshakeResult = result ?? throw new ArgumentNullException(nameof(result));
        lastFailureMessage = null;
        serviceControl = result.Bootstrap.serviceControl;
        TransitionTo(BackendSessionState.Ready);
    }

    internal static void MarkServiceBlocked(RemoteServiceControl control)
    {
        handshakeResult = null;
        serviceControl = control;
        lastFailureMessage = null;
        BackendSessionState blockedState = control?.access switch
        {
            RemoteServiceControl.AccessUpdateRequired => BackendSessionState.UpdateRequired,
            RemoteServiceControl.AccessMaintenance => BackendSessionState.Maintenance,
            RemoteServiceControl.AccessReadOnly => BackendSessionState.ReadOnly,
            _ => BackendSessionState.ServiceUnavailable
        };
        TransitionTo(blockedState);
    }

    internal static void MarkServiceUnavailable(Exception exception)
    {
        handshakeResult = null;
        serviceControl = null;
        lastFailureMessage = exception?.Message;
        TransitionTo(BackendSessionState.ServiceUnavailable);
    }

    internal static void MarkFailed(Exception exception)
    {
        handshakeResult = null;
        serviceControl = null;
        lastFailureMessage = exception?.Message;
        TransitionTo(BackendSessionState.Failed);
    }

    internal static void MarkBypassed()
    {
        handshakeResult = null;
        lastFailureMessage = null;
        serviceControl = null;
        TransitionTo(BackendSessionState.Bypassed);
    }

    static void TransitionTo(BackendSessionState nextState)
    {
        state = nextState;
        if (nextState != BackendSessionState.Ready)
            BossRankings.Clear();
        StateChanged?.Invoke(state);
    }
}
