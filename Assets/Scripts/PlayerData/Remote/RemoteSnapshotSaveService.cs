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
    readonly Func<RemoteEconomySnapshotResponse, CancellationToken, Task> projectGrantedSnapshot;

    public RemoteSnapshotSaveService(
        IRemotePlayerSnapshotDataStore store,
        RemoteSnapshotSaveOutbox outbox,
        Func<RemoteEconomySnapshotResponse, CancellationToken, Task> projectGrantedSnapshot = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        this.projectGrantedSnapshot = projectGrantedSnapshot;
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
        CancellationToken cancellationToken = default,
        string[] mailIds = null,
        bool devProgression = false)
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
            bool recoveredGrant = false;
            for (int index = 0; index < pending.Count; index++)
            {
                PendingRemoteSnapshotSave entry = pending[index];
                RemotePlayerSnapshotSaveResponse replay = await SendAndValidateAsync(
                    playerId, entry.Request, cancellationToken);
                RequireExclusiveRevision(replay, entry.Request);
                adoptAcknowledgement(replay.snapshot);
                if (IsServerGrant(entry.Request))
                {
                    // The receipt may contain rewards that have never reached the
                    // runtime. Project them before capturing another upload.
                    recoveredGrant = true;
                    if (index == pending.Count - 1 && (IsMailClaim(entry.Request)
                        ? SameMailIds(entry.Request.mailIds, mailIds)
                        : devProgression && (mailIds == null || mailIds.Length == 0)))
                    {
                        await ProjectGrantedSnapshotAsync(replay.snapshot, cancellationToken);
                        outbox.Remove(playerId, entry.RequestId);
                        return replay;
                    }
                }
                latest = replay.snapshot;

                if (index < pending.Count - 1)
                    outbox.Remove(playerId, entry.RequestId);
                // Keep the final acknowledged envelope until the next one is
                // durably written. A crash between the two leaves a safe replay.
            }

            if (recoveredGrant)
                await ProjectGrantedSnapshotAsync(latest, cancellationToken);

            RemotePlayerSnapshotSaveRequest current = new()
            {
                requestId = Guid.NewGuid().ToString("N"),
                trigger = trigger.ToString(),
                expectedSnapshotVersion = latest.snapshotVersion,
                snapshot = captureRuntime(latest),
                mailIds = mailIds == null ? null : (string[])mailIds.Clone(),
                devProgression = devProgression
            };
            current = outbox.Enqueue(playerId, current).Request;
            if (pending.Count > 0)
                outbox.Remove(playerId, pending[pending.Count - 1].RequestId);

            RemotePlayerSnapshotSaveResponse saved = await SendAndValidateAsync(playerId, current, cancellationToken);
            RequireExclusiveRevision(saved, current);
            adoptAcknowledgement(saved.snapshot);
            if (IsServerGrant(current))
                await ProjectGrantedSnapshotAsync(saved.snapshot, cancellationToken);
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
        if (IsMailClaim(request)) ValidateMailAcknowledgement(response, request);
        if (request.trigger == nameof(RemotePlayerSnapshotSaveTrigger.RewardedAd)
            && (!response.replayed || response.snapshotVersion == request.expectedSnapshotVersion + 1))
        {
            RemoteResourceState expected = request.snapshot.resources;
            RemoteResourceState actual = response.snapshot.resources;
            if (actual == null || actual.energyAdVersion < 1 || (!response.replayed && actual.energy < expected.energy)
                || actual.energyAdDayKey != expected.energyAdDayKey
                || actual.energyAdsClaimedToday != expected.energyAdsClaimedToday)
                throw new InvalidOperationException("The snapshot API did not acknowledge the rewarded energy grant.");
            if (expected.rewardedAdVersion > 0)
            {
                var expectedClaims = expected.rewardedAdClaims ?? Array.Empty<RewardedAdClaimState>();
                var actualClaims = actual.rewardedAdClaims ?? Array.Empty<RewardedAdClaimState>();
                if (actual.rewardedAdVersion < 1 || expectedClaims.Length != actualClaims.Length)
                    throw new InvalidOperationException("The snapshot API did not acknowledge the rewarded ad limits.");
                for (int index = 0; index < expectedClaims.Length; index++)
                    if (expectedClaims[index].placementId != actualClaims[index].placementId
                        || expectedClaims[index].dayKey != actualClaims[index].dayKey
                        || expectedClaims[index].claimedToday != actualClaims[index].claimedToday)
                        throw new InvalidOperationException("The snapshot API changed the rewarded ad limits.");
            }
        }
        if (request.devProgression && !response.devProgression)
            throw new InvalidOperationException("The server did not acknowledge DEV progression synchronization.");
        return response;
    }

    Task ProjectGrantedSnapshotAsync(RemoteEconomySnapshotResponse snapshot, CancellationToken token)
        => (projectGrantedSnapshot ?? throw new InvalidOperationException(
            "Authoritative projection is required before acknowledging this save."))(snapshot, token);

    static bool IsMailClaim(RemotePlayerSnapshotSaveRequest request) => request.mailIds?.Length > 0;
    static bool IsServerGrant(RemotePlayerSnapshotSaveRequest request) => IsMailClaim(request) || request.devProgression;

    static bool SameMailIds(string[] first, string[] second) => second?.Length > 0
        && first.Length == second.Length && new HashSet<string>(first, StringComparer.Ordinal).SetEquals(second);

    static void ValidateMailAcknowledgement(RemotePlayerSnapshotSaveResponse response, RemotePlayerSnapshotSaveRequest request)
    {
        if (response.claimedMailIds == null || response.skippedMails == null
            || response.committedSnapshotVersion <= request.expectedSnapshotVersion)
            throw new InvalidOperationException("The mailbox batch acknowledgement is incomplete.");
        HashSet<string> remaining = new(request.mailIds, StringComparer.Ordinal);
        foreach (string id in response.claimedMailIds)
            if (!remaining.Remove(id)) throw new InvalidOperationException("Unexpected claimed mail ID.");
        foreach (RemoteMailClaimFailure failure in response.skippedMails)
            if (failure == null || string.IsNullOrWhiteSpace(failure.error) || !remaining.Remove(failure.mailId))
                throw new InvalidOperationException("Unexpected skipped mail ID.");
        if (remaining.Count != 0) throw new InvalidOperationException("The mailbox batch acknowledgement is incomplete.");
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
        long expected = IsMailClaim(request) ? response.committedSnapshotVersion : (long)request.expectedSnapshotVersion + 1;
        if (response.snapshotVersion != expected)
            throw new InvalidOperationException(
                "The server snapshot advanced after this save. Restart to restore the latest server state.");
    }
}
