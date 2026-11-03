using System;
using System.Threading;
using System.Threading.Tasks;

public enum TutorialMode { FirstRun, Replay }
public enum TutorialResult { Completed, ExitedByUser, Busy, ResumeRequired, Failed, CanceledByAccountChange }

[Serializable]
public sealed class TutorialCheckpoint
{
    public int completedWave;
    public string[] choices = Array.Empty<string>();
    public int level = 1;
    public int exp;

    public TutorialCheckpoint Copy() => new TutorialCheckpoint
    {
        completedWave = completedWave, choices = (string[])choices.Clone(), level = level, exp = exp
    };
}

[Serializable]
public sealed class TutorialProgress
{
    public string playerId;
    public string tutorialId = TutorialCatalog.Id;
    public int eligibleVersion;
    public bool exempt;
    public int contentVersion = TutorialCatalog.Version;
    public string status = "NOT_STARTED";
    public string runId = "";
    public int revision;
    public TutorialCheckpoint checkpoint = new TutorialCheckpoint();
    public bool Completed => status == "COMPLETED";
    public bool RequiresFirstRun => !exempt && eligibleVersion > 0 && !Completed;
}

public readonly struct TutorialLaunchRequest
{
    public readonly TutorialMode Mode;
    public readonly string TutorialId;
    public readonly int ContentVersion;
    public readonly object ReturnRoute;
    public TutorialLaunchRequest(TutorialMode mode, object returnRoute = null,
        string tutorialId = TutorialCatalog.Id, int contentVersion = TutorialCatalog.Version)
    { Mode = mode; TutorialId = tutorialId; ContentVersion = contentVersion; ReturnRoute = returnRoute; }
}

public interface ITutorialProgressStore : IDisposable
{
    Task<TutorialProgress> LoadAsync(CancellationToken token);
    Task<TutorialProgress> StartAsync(CancellationToken token);
    Task<TutorialProgress> CommitAsync(TutorialCheckpoint checkpoint, CancellationToken token);
}

// Scene/UI adapters own Unity references. Core never searches scenes or knows menu names.
public interface ITutorialHost
{
    bool CanBegin { get; }
    bool IsAccountCurrent { get; }
    Task PrepareAsync(TutorialLaunchRequest request, CancellationToken token);
    void PrepareWave(TutorialDirector director, TutorialCheckpoint checkpoint);
    Task<TutorialCheckpoint> PlayWaveAsync(TutorialDirector director, CancellationToken token);
    Task WaitForRetryAsync(bool networkFailure, CancellationToken token);
    void ShowSaving();
    Task ShowCompletedAsync(TutorialMode mode, CancellationToken token);
    void Restore(TutorialLaunchRequest request, TutorialResult result);
}

public interface ITutorialSession : IDisposable
{
    Task<TutorialResult> RunAsync(CancellationToken token);
    void Stop();
}

public sealed class TutorialAdmissionException : InvalidOperationException
{
    public TutorialResult Result { get; }
    public TutorialAdmissionException(TutorialResult result) : base(result.ToString()) { Result = result; }
}
