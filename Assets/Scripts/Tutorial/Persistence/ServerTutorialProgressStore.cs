using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public sealed class TutorialPersistenceException : Exception
{
    public TutorialPersistenceException(Exception cause) : base("Tutorial progress could not be confirmed.", cause) { }
}

public sealed class ServerTutorialProgressStore : ITutorialProgressStore
{
    readonly IRemoteTutorialDataStore remote;
    readonly TutorialCommandOutbox outbox;
    readonly Func<bool> accountCurrent;
    readonly string playerId;
    readonly SemaphoreSlim commands = new SemaphoreSlim(1, 1);
    TutorialProgress progress;
    bool disposed;

    public ServerTutorialProgressStore(IRemoteTutorialDataStore remote, TutorialCommandOutbox outbox,
        TutorialProgress bootstrap, Func<bool> accountCurrent)
    {
        if (bootstrap == null || string.IsNullOrEmpty(bootstrap.playerId))
            throw new ArgumentException("Tutorial entry requires bootstrap account metadata.", nameof(bootstrap));
        this.remote = remote; this.outbox = outbox; playerId = bootstrap.playerId; this.accountCurrent = accountCurrent;
        // A new session always starts at wave 1, including accounts with old server checkpoints.
        progress = new TutorialProgress
        {
            playerId = playerId, eligibleVersion = bootstrap.eligibleVersion, exempt = bootstrap.exempt,
            status = bootstrap.Completed ? "COMPLETED" : "NOT_STARTED"
        };
    }

    public static ServerTutorialProgressStore Create()
    {
        var settings = ProjectSBackendSettings.LoadFromResources();
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        string player = state?.playerId;
        if (!BackendSession.CanEnterGameplay || string.IsNullOrEmpty(player) || state.profile == null)
            throw new InvalidOperationException("Tutorial first run requires a server account.");
        string environment = settings.Environment;
        return new ServerTutorialProgressStore(new RemotePlayerDataStore(settings),
            new TutorialCommandOutbox(Path.Combine(Application.persistentDataPath, "ProjectS", "tutorial-outbox"), environment, player),
            new TutorialProgress
            {
                playerId = player, eligibleVersion = state.tutorialEligibleVersion, exempt = state.tutorialEligibleVersion == 0,
                status = state.profile.tutorialComplete ? "COMPLETED" : "NOT_STARTED"
            }, () => BackendSession.CanEnterGameplay && !PlayerAccountReset.IsBlocking
                && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == player
                && ProjectSBackendSettings.LoadFromResources()?.Environment == environment);
    }

    public async Task<TutorialProgress> LoadAsync(CancellationToken token)
    {
        await commands.WaitAsync(token);
        try { Check(token); await RecoverCompletionAsync(token); return progress; }
        finally { commands.Release(); }
    }
    public async Task<TutorialProgress> StartAsync(CancellationToken token)
    {
        await commands.WaitAsync(token);
        try
        {
            Check(token);
            if (!progress.Completed)
            {
                if (progress.exempt || progress.eligibleVersion != TutorialCatalog.Version)
                    throw new InvalidOperationException("The account is not eligible for this tutorial.");
                progress.status = "RUNNING";
            }
            return progress;
        }
        finally { commands.Release(); }
    }
    public async Task<TutorialProgress> CommitAsync(TutorialCheckpoint checkpoint, CancellationToken token)
    {
        TutorialCatalog.Validate(checkpoint);
        await commands.WaitAsync(token);
        try
        {
            Check(token);
            if (progress.Completed) return progress;
            if (checkpoint.completedWave != progress.checkpoint.completedWave + 1)
                throw new InvalidOperationException("Tutorial checkpoint is not consecutive.");
            if (checkpoint.completedWave < TutorialCatalog.WaveCount)
            {
                progress.checkpoint = checkpoint.Copy();
                return progress;
            }
            // Save no gameplay state. Only a finished tutorial needs durable retry identity.
            if (outbox.Load() == null)
                outbox.Save(new PendingTutorialCommand
                {
                    operation = "complete", request = new RemoteTutorialCheckpointRequest { requestId = Guid.NewGuid().ToString() }
                });
            await RecoverCompletionAsync(token);
            if (!progress.Completed) throw new InvalidDataException("Tutorial completion was not confirmed.");
            return progress;
        }
        catch (RemotePlayerApiException error) when (error.StatusCode <= 0 || error.StatusCode >= 500 || error.StatusCode == 429)
        { throw new TutorialPersistenceException(error); }
        catch (InvalidDataException error) { throw new TutorialPersistenceException(error); }
        catch (IOException error) { throw new TutorialPersistenceException(error); }
        finally { commands.Release(); }
    }
    async Task RecoverCompletionAsync(CancellationToken token)
    {
        var pending = outbox.Load();
        if (pending == null) return;
        Check(token);
        if (pending.operation != "complete" || progress.Completed)
        {
            // Abandon intermediate commands left by the old per-wave implementation.
            outbox.Clear();
            return;
        }
        // A legacy final command is also a completed playthrough. Report it using the new contract.
        var completion = new PendingTutorialCommand { operation = "complete", request = new RemoteTutorialCheckpointRequest
        {
            requestId = pending.request.requestId, tutorialId = pending.request.tutorialId,
            contentVersion = pending.request.contentVersion
        } };
        TutorialProgress loaded;
        try { loaded = await remote.ExecuteTutorialAsync(completion, token); }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "TUTORIAL_REQUEST_MISMATCH"
            || error.ErrorCode == "TUTORIAL_ALREADY_COMPLETED")
        {
            // The old final payload may already have committed with this request ID.
            Check(token);
            loaded = await remote.LoadTutorialAsync(token);
        }
        Check(token);
        if (loaded == null || loaded.playerId != playerId || loaded.tutorialId != TutorialCatalog.Id
            || loaded.contentVersion != TutorialCatalog.Version || !loaded.Completed)
            throw new InvalidDataException("Tutorial completion does not match the requested account/content.");
        progress = loaded;
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        if (state?.playerId == playerId && state.profile != null) state.profile.tutorialComplete = true;
        outbox.Clear();
    }
    void Check(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || !accountCurrent()) throw new OperationCanceledException("Tutorial account changed.");
    }
    public void Dispose() { disposed = true; (remote as IDisposable)?.Dispose(); }
}
