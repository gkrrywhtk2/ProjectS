using System;
using UnityEngine;

// Consumers may subscribe to analytics without coupling training to a vendor or network request.
public readonly struct TutorialTelemetryEvent
{
    public readonly string TutorialId, StepId, EventName, HintReason;
    public readonly int ContentVersion, RunGeneration;
    public readonly TutorialMode Mode;
    public readonly float ElapsedSeconds;
    public TutorialTelemetryEvent(string name, string step, string reason, TutorialMode mode, int generation, float seconds)
    { TutorialId = TutorialCatalog.Id; ContentVersion = TutorialCatalog.Version; EventName = name;
        StepId = step; HintReason = reason; Mode = mode; RunGeneration = generation; ElapsedSeconds = seconds; }
}
public static class TutorialTelemetry
{
    public static event Action<TutorialTelemetryEvent> Published;
    public static void Publish(TutorialTelemetryEvent value) { Published?.Invoke(value); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { Published = null; }
}
