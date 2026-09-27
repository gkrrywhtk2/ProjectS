using System;
using UnityEngine;

public enum BackendSessionState
{
    NotStarted,
    Connecting,
    Ready,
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

    public static BackendSessionState State => state;
    public static RemoteGuestBootstrapResult HandshakeResult => handshakeResult;
    public static string LastFailureMessage => lastFailureMessage;
    public static bool CanEnterGameplay => state == BackendSessionState.Ready
        || state == BackendSessionState.Bypassed;

    public static event Action<BackendSessionState> StateChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetForApplicationLaunch()
    {
        state = BackendSessionState.NotStarted;
        handshakeResult = null;
        lastFailureMessage = null;
        StateChanged = null;
    }

    internal static void MarkConnecting()
    {
        handshakeResult = null;
        lastFailureMessage = null;
        TransitionTo(BackendSessionState.Connecting);
    }

    internal static void MarkReady(RemoteGuestBootstrapResult result)
    {
        handshakeResult = result ?? throw new ArgumentNullException(nameof(result));
        lastFailureMessage = null;
        TransitionTo(BackendSessionState.Ready);
    }

    internal static void MarkFailed(Exception exception)
    {
        handshakeResult = null;
        lastFailureMessage = exception?.Message;
        TransitionTo(BackendSessionState.Failed);
    }

    internal static void MarkBypassed()
    {
        handshakeResult = null;
        lastFailureMessage = null;
        TransitionTo(BackendSessionState.Bypassed);
    }

    static void TransitionTo(BackendSessionState nextState)
    {
        state = nextState;
        StateChanged?.Invoke(state);
    }
}
