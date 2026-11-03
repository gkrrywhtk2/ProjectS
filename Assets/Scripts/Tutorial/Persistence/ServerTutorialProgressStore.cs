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
        string playerId, Func<bool> accountCurrent)
    { this.remote = remote; this.outbox = outbox; this.playerId = playerId; this.accountCurrent = accountCurrent; }

    public static ServerTutorialProgressStore Create()
    {
        var settings = ProjectSBackendSettings.LoadFromResources();
        string player = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        if (!BackendSession.CanEnterGameplay || string.IsNullOrEmpty(player))
            throw new InvalidOperationException("Tutorial first run requires a server account.");
        string environment = settings.Environment;
        return new ServerTutorialProgressStore(new RemotePlayerDataStore(settings),
            new TutorialCommandOutbox(Path.Combine(Application.persistentDataPath, "ProjectS", "tutorial-outbox"), environment, player),
            player, () => BackendSession.CanEnterGameplay && !PlayerAccountReset.IsBlocking
                && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == player
                && ProjectSBackendSettings.LoadFromResources()?.Environment == environment);
    }

    public async Task<TutorialProgress> LoadAsync(CancellationToken token)
    {
        await commands.WaitAsync(token);
        try { Check(token); await RecoverAsync(token); return await ReadAsync(token); }
        finally { commands.Release(); }
    }
    public async Task<TutorialProgress> StartAsync(CancellationToken token)
    {
        await commands.WaitAsync(token);
        try
        {
            Check(token); await RecoverAsync(token); await ReadAsync(token);
            if (progress.status != "NOT_STARTED") return progress;
            return await SendNewAsync("start", null, token);
        }
        finally { commands.Release(); }
    }
    public async Task<TutorialProgress> CommitAsync(TutorialCheckpoint checkpoint, CancellationToken token)
    {
        TutorialCatalog.Validate(checkpoint);
        await commands.WaitAsync(token);
        try
        {
            Check(token); await RecoverAsync(token); await ReadAsync(token);
            // A lost reply or a second device may already have advanced the run.
            if (progress.Completed || progress.checkpoint.completedWave >= checkpoint.completedWave) return progress;
            if (checkpoint.completedWave != progress.checkpoint.completedWave + 1)
                throw new InvalidOperationException("Tutorial checkpoint is not consecutive.");
            return await SendNewAsync(checkpoint.completedWave == 5 ? "complete" : "checkpoint", checkpoint, token);
        }
        catch (RemotePlayerApiException error) when (error.StatusCode <= 0 || error.StatusCode >= 500 || error.StatusCode == 429)
        { throw new TutorialPersistenceException(error); }
        catch (IOException error) { throw new TutorialPersistenceException(error); }
        finally { commands.Release(); }
    }
    async Task<TutorialProgress> SendNewAsync(string operation, TutorialCheckpoint checkpoint, CancellationToken token)
    {
        var command = new PendingTutorialCommand { operation = operation, request = new RemoteTutorialCheckpointRequest
        {
            requestId = Guid.NewGuid().ToString(), runId = progress.runId, expectedRevision = progress.revision,
            checkpoint = checkpoint?.Copy()
        } };
        Check(token); outbox.Save(command);
        await RecoverAsync(token);
        return progress;
    }
    async Task RecoverAsync(CancellationToken token)
    {
        var pending = outbox.Load();
        if (pending == null) return;
        try { await remote.ExecuteTutorialAsync(pending, token); }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "TUTORIAL_REVISION_CONFLICT" || error.ErrorCode == "TUTORIAL_ALREADY_COMPLETED")
        {
            // Read and validate canonical progress before discarding an obsolete command.
            Check(token);
            await ReadAsync(token);
            if (!progress.Completed && progress.revision <= pending.request.expectedRevision) throw;
        }
        Check(token);
        await ReadAsync(token);
        Check(token); outbox.Clear();
    }
    async Task<TutorialProgress> ReadAsync(CancellationToken token)
    {
        var loaded = await remote.LoadTutorialAsync(token);
        Check(token);
        if (loaded == null || loaded.playerId != playerId || loaded.tutorialId != TutorialCatalog.Id
            || loaded.contentVersion != TutorialCatalog.Version)
            throw new InvalidDataException("Tutorial response does not match the requested account/content.");
        TutorialCatalog.Validate(loaded.checkpoint);
        progress = loaded;
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        if (loaded.Completed && state?.playerId == playerId && state.profile != null) state.profile.tutorialComplete = true;
        return progress;
    }
    void Check(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (disposed || !accountCurrent()) throw new OperationCanceledException("Tutorial account changed.");
    }
    public void Dispose() { disposed = true; (remote as IDisposable)?.Dispose(); }
}
