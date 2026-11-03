using System;
using UnityEngine;

public static class CombatSessionContext
{
    static object owner;
    public static bool IsTutorial => owner != null;
    public static bool EntryPending { get; set; }
    public static bool SuppressLobbyPresentation => IsTutorial || EntryPending;
    public static TutorialMode TutorialMode { get; private set; }
    public static int Generation { get; private set; }
    public static event Action ExitRequested;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { owner = null; EntryPending = false; Generation = 0; ExitRequested = null; }
    public static void Begin(object sessionOwner, TutorialMode mode)
    {
        if (owner != null) throw new InvalidOperationException("A training session is already active.");
        owner = sessionOwner ?? throw new ArgumentNullException(nameof(sessionOwner));
        TutorialMode = mode; Generation++;
    }
    public static void End(object sessionOwner)
    { if (ReferenceEquals(owner, sessionOwner)) { owner = null; Generation++; } }
    public static void RequestExit() { if (IsTutorial) ExitRequested?.Invoke(); }
}
