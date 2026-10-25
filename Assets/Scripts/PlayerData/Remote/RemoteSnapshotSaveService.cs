using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// The server definitively rejected an obsolete snapshot. Project Snapshot
/// before accepting another save; recapturing the old runtime here would
/// overwrite the newer battle economy.
/// </summary>
public sealed class RemoteSnapshotProgressionConflictException : Exception
{
    public RemoteEconomySnapshotResponse Snapshot { get; }

    public RemoteSnapshotProgressionConflictException(RemoteEconomySnapshotResponse snapshot, Exception innerException = null)
        : base("The saved snapshot predates player progression. Restore the authoritative snapshot before saving again.", innerException)
    {
        Snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    }
}

/// <summary>
/// Serializes full snapshot writes and replays the exact persisted request ID
/// after an uncertain response. The caller owns runtime projection; this
/// service owns the network acknowledgement and durable request lifecycle.
/// </summary>
public sealed class RemoteSnapshotSaveService
{
    readonly IRemotePlayerSnapshotDataStore store;
    readonly RemoteSnapshotSaveOutbox outbox;
    readonly SemaphoreSlim gate = new(1, 1);

    public RemoteSnapshotSaveService(
        IRemotePlayerSnapshotDataStore store,
        RemoteSnapshotSaveOutbox outbox)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
    }

    public async Task<RemotePlayerSnapshotSaveResponse> RecoverPendingAsync(
        string playerId,
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            RemotePlayerSnapshotSaveResponse latest = null;
            RemoteSnapshotProgressionConflictException progressionConflict = null;
            foreach (PendingRemoteSnapshotSave pending in outbox.LoadAll(playerId))
            {
                try
                {
                    latest = await SendAndValidateAsync(playerId, pending.Request, cancellationToken);
                    outbox.Remove(playerId, pending.RequestId);
                    if (progressionConflict != null)
                        progressionConflict = new RemoteSnapshotProgressionConflictException(latest.snapshot, progressionConflict);
                }
                catch (RemoteSnapshotProgressionConflictException conflict)
                {
                    // Continue examining durable envelopes. Each obsolete one
                    // must receive its own definitive rejection before removal.
                    progressionConflict = conflict;
                }
            }
            if (progressionConflict != null) throw progressionConflict;
            return latest;
        }
        finally { gate.Release(); }
    }

    public async Task<RemotePlayerSnapshotSaveResponse> SaveAsync(
        string playerId,
        RemotePlayerSnapshotSaveTrigger trigger,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement,
        CancellationToken cancellationToken = default)
    {
        if (readBaseline == null) throw new ArgumentNullException(nameof(readBaseline));
        if (captureRuntime == null) throw new ArgumentNullException(nameof(captureRuntime));
        if (adoptAcknowledgement == null) throw new ArgumentNullException(nameof(adoptAcknowledgement));

        await gate.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<PendingRemoteSnapshotSave> pending = outbox.LoadAll(playerId);
            RemoteEconomySnapshotResponse latest = readBaseline();
            if (latest == null)
                throw new InvalidOperationException("The backend bootstrap snapshot is unavailable.");
            for (int index = 0; index < pending.Count; index++)
            {
                PendingRemoteSnapshotSave entry = pending[index];
                RemotePlayerSnapshotSaveResponse replay = await SendAndValidateAsync(
                    playerId, entry.Request, cancellationToken);
                RequireExclusiveRevision(replay, entry.Request);
                adoptAcknowledgement(replay.snapshot);
                latest = replay.snapshot;

                if (index < pending.Count - 1)
                    outbox.Remove(playerId, entry.RequestId);
                // Keep the final acknowledged envelope until the next one is
                // durably written. A crash between the two leaves a safe replay.
            }

            RemotePlayerSnapshotSaveRequest current = new()
            {
                requestId = Guid.NewGuid().ToString("N"),
                trigger = trigger.ToString(),
                expectedSnapshotVersion = latest.snapshotVersion,
                snapshot = captureRuntime(latest)
            };
            current = outbox.Enqueue(playerId, current).Request;
            if (pending.Count > 0)
                outbox.Remove(playerId, pending[pending.Count - 1].RequestId);

            RemotePlayerSnapshotSaveResponse saved = await SendAndValidateAsync(playerId, current, cancellationToken);
            RequireExclusiveRevision(saved, current);
            adoptAcknowledgement(saved.snapshot);
            outbox.Remove(playerId, current.requestId);
            return saved;
        }
        finally { gate.Release(); }
    }

    async Task<RemotePlayerSnapshotSaveResponse> SendAndValidateAsync(
        string playerId,
        RemotePlayerSnapshotSaveRequest request,
        CancellationToken cancellationToken)
    {
        RemotePlayerSnapshotSaveResponse response;
        try { response = await store.SaveAllAsync(request, cancellationToken); }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409
            && (string.Equals(error.ErrorCode, "PROGRESSION_REVISION_CONFLICT", StringComparison.Ordinal)
                || string.Equals(error.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal)))
        {
            if (store is not IRemotePlayerProgressionDataStore progressionStore) throw;
            RemotePlayerProgressionResponse recovered = await progressionStore.LoadPlayerProgressionAsync(cancellationToken);
            RemoteEconomySnapshotResponse snapshot = recovered?.snapshot;
            // Admin edits advance both revisions. /save-all checks the snapshot
            // revision first, so recover this rejection only when the newer
            // progression revision proves that this upload is obsolete too.
            if (string.Equals(error.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal)
                && (snapshot == null || recovered.progression == null
                    || snapshot.snapshotVersion <= request.expectedSnapshotVersion
                    || recovered.progression.version <= (request.snapshot?.profileState?.profile?.progressionVersion ?? 0)))
                throw;
            if (snapshot?.profileState?.profile == null || recovered.progression == null
                || !string.Equals(snapshot.profileState.playerId, playerId, StringComparison.Ordinal)
                || snapshot.profileState.profile.progressionVersion != recovered.progression.version)
                throw new InvalidOperationException("Progression recovery returned an invalid authoritative snapshot.", error);
            // Remove only the envelope that the server proved was rejected,
            // and only after its replacement state is available to the caller.
            outbox.Remove(playerId, request.requestId);
            throw new RemoteSnapshotProgressionConflictException(snapshot, error);
        }
        if (response == null
            || response.snapshot == null
            || !string.Equals(response.requestId, request.requestId, StringComparison.Ordinal)
            || response.snapshotVersion != response.snapshot.snapshotVersion
            || response.snapshotVersion <= request.expectedSnapshotVersion)
            throw new InvalidOperationException("The snapshot API returned an invalid acknowledgement.");
        return response;
    }

    static void RequireExclusiveRevision(
        RemotePlayerSnapshotSaveResponse response,
        RemotePlayerSnapshotSaveRequest request)
    {
        // The replay endpoint returns the *current* economy snapshot. If
        // another writer advanced it after our request committed, the live
        // managers may be older. Uploading them against that newer revision
        // would silently overwrite the other writer's progress. Startup
        // recovery can safely project the current server snapshot instead.
        if ((long)response.snapshotVersion != (long)request.expectedSnapshotVersion + 1)
            throw new InvalidOperationException(
                "The server snapshot advanced after this save. Restart to restore the latest server state.");
    }
}
