using System;
using System.Threading;
using System.Threading.Tasks;

public enum RemoteUserProfileSyncStatus
{
    Disabled,
    Active,
    Migrated,
    ExistingServerProfile,
    RevisionConflict
}

public sealed class RemoteUserProfileSyncResult
{
    public RemoteUserProfileSyncStatus Status { get; }
    public RemotePlayerState State { get; }
    public bool Replayed { get; }
    public bool HasPendingCommand { get; }

    public RemoteUserProfileSyncResult(
        RemoteUserProfileSyncStatus status,
        RemotePlayerState state,
        bool replayed,
        bool hasPendingCommand)
    {
        Status = status;
        State = state;
        Replayed = replayed;
        HasPendingCommand = hasPendingCommand;
    }
}

/// <summary>
/// Implements the profile migration and write-through cache boundary. A local
/// JSON write happens first; only the small profile projection is persisted in
/// the outbox and sent to the API. Any retry uses the exact same request ID.
/// </summary>
public sealed class RemoteUserProfileSyncService : IDisposable
{
    const int MaxCommandAttempts = 3;
    const int BaseRetryDelayMilliseconds = 250;

    readonly IRemotePlayerDataStore remoteDataStore;
    readonly IDisposable ownedRemoteDataStore;
    readonly SemaphoreSlim syncGate = new(1, 1);

    RemotePlayerState currentState;
    bool disposed;

    public RemotePlayerState CurrentState => currentState;

    public RemoteUserProfileSyncService(ProjectSBackendSettings settings)
        : this(new RemotePlayerDataStore(
            settings ?? throw new ArgumentNullException(nameof(settings))))
    {
    }

    // Kept public so the editor test assembly can exercise the exact command flow
    // with a deterministic in-memory transport.
    public RemoteUserProfileSyncService(IRemotePlayerDataStore remoteDataStore)
    {
        this.remoteDataStore = remoteDataStore
            ?? throw new ArgumentNullException(nameof(remoteDataStore));
        ownedRemoteDataStore = remoteDataStore as IDisposable;
    }

    /// <summary>
    /// Reads the server profile and performs the one explicitly scoped legacy
    /// migration only when the server profile is blank. It never uploads level,
    /// economy, progress, or the unlocked-icon list.
    /// </summary>
    public async Task<RemoteUserProfileSyncResult> InitializeAsync(
        UserProfileData localProfile,
        RemotePlayerState bootstrapState = null,
        CancellationToken cancellationToken = default)
    {
        return await SynchronizeAsync(
            localProfile,
            bootstrapState,
            sendCurrentProjection: false,
            cancellationToken);
    }

    /// <summary>
    /// Flushes an existing command first, then writes the current profile
    /// projection if it differs from the latest acknowledged server state.
    /// </summary>
    public async Task<RemoteUserProfileSyncResult> SaveProjectionAsync(
        UserProfileData localProfile,
        RemotePlayerState bootstrapState = null,
        CancellationToken cancellationToken = default)
    {
        return await SynchronizeAsync(
            localProfile,
            bootstrapState,
            sendCurrentProjection: true,
            cancellationToken);
    }

    async Task<RemoteUserProfileSyncResult> SynchronizeAsync(
        UserProfileData localProfile,
        RemotePlayerState bootstrapState,
        bool sendCurrentProjection,
        CancellationToken cancellationToken)
    {
        if (localProfile == null)
        {
            throw new ArgumentNullException(nameof(localProfile));
        }

        ThrowIfDisposed();
        await syncGate.WaitAsync(cancellationToken);
        try
        {
            RemoteUserProfileSyncStatus status = RemoteUserProfileSyncStatus.Active;
            bool replayed = false;
            currentState ??= bootstrapState;
            if (currentState == null)
            {
                currentState = (await remoteDataStore.LoadProfileAsync(cancellationToken)).state;
            }

            EnsureValidState(currentState);
            string playerId = currentState.playerId;
            // Capture the caller's intended local projection before applying a
            // server cache. Otherwise a normal name/icon save would be replaced
            // by the older remote value before its command is created.
            RemotePlayerProfile desiredProjection = sendCurrentProjection
                ? RemoteUserProfileProjection.FromLocal(localProfile, currentState.profile)
                : null;
            PendingRemotePlayerProfileCommand pending = RemotePlayerCommandOutbox.LoadProfileCommand(playerId);

            if (pending != null
                && string.Equals(
                    pending.command,
                    RemotePlayerCommandNames.MigrateLegacyUserProfileV1,
                    StringComparison.Ordinal)
                && RemoteUserProfileProjection.IsMigrationComplete(currentState))
            {
                // The server state marker proves the migration committed even if
                // the app was terminated before its response reached the client.
                RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
                pending = null;
            }

            if (pending != null)
            {
                RemotePlayerMutationResponse pendingResponse = await ExecuteAsync(pending, cancellationToken);
                currentState = pendingResponse.state;
                replayed |= pendingResponse.replayed;
                RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
                status = string.Equals(
                    pending.command,
                    RemotePlayerCommandNames.MigrateLegacyUserProfileV1,
                    StringComparison.Ordinal)
                    ? RemoteUserProfileSyncStatus.Migrated
                    : RemoteUserProfileSyncStatus.Active;
            }

            if (!RemoteUserProfileProjection.IsMigrationComplete(currentState))
            {
                if (RemoteUserProfileProjection.IsServerProfileUninitialized(currentState.profile))
                {
                    PendingRemotePlayerProfileCommand migration = CreatePendingCommand(
                        RemotePlayerCommandNames.MigrateLegacyUserProfileV1,
                        currentState,
                        RemoteUserProfileProjection.FromLocal(localProfile, currentState.profile));
                    RemotePlayerCommandOutbox.SaveProfileCommand(playerId, migration);
                    RemotePlayerMutationResponse migrationResponse = await ExecuteAsync(migration, cancellationToken);
                    currentState = migrationResponse.state;
                    replayed |= migrationResponse.replayed;
                    RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
                    status = RemoteUserProfileSyncStatus.Migrated;
                }
                else
                {
                    // A pre-existing remote profile (for example from the old
                    // validation API) is never overwritten by a local cache.
                    status = RemoteUserProfileSyncStatus.ExistingServerProfile;
                }
            }

            RemoteUserProfileProjection.ApplyToLocalCache(localProfile, currentState);

            if (sendCurrentProjection
                && RemoteUserProfileProjection.IsMigrationComplete(currentState))
            {
                desiredProjection.tutorialComplete = currentState.profile != null
                    && currentState.profile.tutorialComplete;
                if (!RemoteUserProfileProjection.IsEquivalent(desiredProjection, currentState.profile))
                {
                    PendingRemotePlayerProfileCommand update = CreatePendingCommand(
                        RemotePlayerCommandNames.SetUserProfile,
                        currentState,
                        desiredProjection);
                    RemotePlayerCommandOutbox.SaveProfileCommand(playerId, update);
                    RemotePlayerMutationResponse updateResponse = await ExecuteAsync(update, cancellationToken);
                    currentState = updateResponse.state;
                    replayed |= updateResponse.replayed;
                    RemotePlayerCommandOutbox.ClearProfileCommand(playerId);
                    RemoteUserProfileProjection.ApplyToLocalCache(localProfile, currentState);
                }
            }

            return new RemoteUserProfileSyncResult(status, currentState, replayed, false);
        }
        catch (RemotePlayerApiException exception)
            when (string.Equals(exception.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal))
        {
            currentState = (await remoteDataStore.LoadProfileAsync(cancellationToken)).state;
            EnsureValidState(currentState);
            RemotePlayerCommandOutbox.ClearProfileCommand(currentState.playerId);
            RemoteUserProfileProjection.ApplyToLocalCache(localProfile, currentState);
            return new RemoteUserProfileSyncResult(
                RemoteUserProfileSyncStatus.RevisionConflict,
                currentState,
                false,
                false);
        }
        finally
        {
            syncGate.Release();
        }
    }

    static PendingRemotePlayerProfileCommand CreatePendingCommand(
        string command,
        RemotePlayerState state,
        RemotePlayerProfile profile = null)
    {
        EnsureValidState(state);
        return new PendingRemotePlayerProfileCommand
        {
            command = command,
            requestId = Guid.NewGuid().ToString("N"),
            expectedVersion = state.version,
            profile = profile ?? throw new ArgumentNullException(nameof(profile))
        };
    }

    async Task<RemotePlayerMutationResponse> ExecuteAsync(
        PendingRemotePlayerProfileCommand command,
        CancellationToken cancellationToken)
    {
        Exception lastFailure = null;
        int attempts = remoteDataStore is RemotePlayerDataStore ? 1 : MaxCommandAttempts;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                return await ExecuteOnceAsync(command, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (RemotePlayerApiException exception) when (!IsRetryable(exception))
            {
                throw;
            }
            catch (Exception exception)
            {
                lastFailure = exception;
                if (attempt >= attempts)
                {
                    break;
                }

                await Task.Delay(BaseRetryDelayMilliseconds * attempt, cancellationToken);
            }
        }

        throw new InvalidOperationException(
            $"Remote command '{command.command}' failed after {attempts} attempts.",
            lastFailure);
    }

    async Task<RemotePlayerMutationResponse> ExecuteOnceAsync(
        PendingRemotePlayerProfileCommand command,
        CancellationToken cancellationToken)
    {
        if (string.Equals(
                command.command,
                RemotePlayerCommandNames.MigrateLegacyUserProfileV1,
                StringComparison.Ordinal))
        {
            return await remoteDataStore.MigrateLegacyUserProfileAsync(
                command.profile,
                command.expectedVersion,
                command.requestId,
                cancellationToken);
        }

        return await remoteDataStore.SaveProfileAsync(
            command.profile,
            command.expectedVersion,
            command.requestId,
            cancellationToken);
    }

    static bool IsRetryable(RemotePlayerApiException exception)
    {
        if (exception == null)
        {
            return false;
        }

        if (string.Equals(exception.ErrorCode, "CLIENT_UPDATE_REQUIRED", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "SERVICE_MAINTENANCE", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "SERVICE_READ_ONLY", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "SERVICE_CONTROL_UNAVAILABLE", StringComparison.Ordinal))
        {
            return false;
        }

        return exception.StatusCode == 0
            || exception.StatusCode == 408
            || exception.StatusCode == 429
            || exception.StatusCode >= 500
            || string.Equals(exception.ErrorCode, "RETRY_LATER", StringComparison.Ordinal);
    }

    static void EnsureValidState(RemotePlayerState state)
    {
        if (state == null
            || string.IsNullOrWhiteSpace(state.playerId)
            || state.version < 1)
        {
            throw new InvalidOperationException("The guest backend returned an incomplete player state.");
        }
    }

    void ThrowIfDisposed()
    {
        if (disposed)
        {
            throw new ObjectDisposedException(nameof(RemoteUserProfileSyncService));
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        ownedRemoteDataStore?.Dispose();
        syncGate.Dispose();
    }
}
