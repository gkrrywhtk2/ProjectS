using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public enum RemoteEconomySyncStatus
{
    Ready,
    Migrated,
    RevisionConflict
}

public sealed class RemoteEconomySyncResult
{
    public RemoteEconomySyncStatus Status { get; }
    public RemoteEconomySnapshotResponse Snapshot { get; }
    public bool Replayed { get; }

    public RemoteEconomySyncResult(
        RemoteEconomySyncStatus status,
        RemoteEconomySnapshotResponse snapshot,
        bool replayed)
    {
        Status = status;
        Snapshot = snapshot;
        Replayed = replayed;
    }
}

public sealed class RemoteEconomyCommandResult
{
    public bool IsSuccess { get; }
    public string ErrorCode { get; }
    public bool Replayed { get; }
    public RemoteEconomySnapshotResponse Snapshot { get; }

    RemoteEconomyCommandResult(
        bool isSuccess,
        string errorCode,
        bool replayed,
        RemoteEconomySnapshotResponse snapshot)
    {
        IsSuccess = isSuccess;
        ErrorCode = errorCode;
        Replayed = replayed;
        Snapshot = snapshot;
    }

    public static RemoteEconomyCommandResult Success(
        RemoteEconomySnapshotResponse snapshot,
        bool replayed)
    {
        return new RemoteEconomyCommandResult(true, null, replayed, snapshot);
    }

    public static RemoteEconomyCommandResult Failure(
        string errorCode,
        RemoteEconomySnapshotResponse snapshot)
    {
        return new RemoteEconomyCommandResult(false, errorCode, false, snapshot);
    }
}

/// <summary>
/// Owns the one-time wallet/rune migration and the durable command boundary.
/// Every mutation is written to the local outbox before it reaches the API,
/// then the complete aggregate is re-read before local caches are updated.
/// This keeps a lost response from becoming a duplicate sell, equip, or rename.
/// </summary>
public sealed class RemoteEconomySyncService : IDisposable
{
    const int MaxCommandAttempts = 3;
    const int RetryDelayMilliseconds = 250;
    const int RuneMigrationBatchSize = 25;

    readonly IRemoteEconomyDataStore remoteDataStore;
    readonly IDisposable ownedRemoteDataStore;
    readonly SemaphoreSlim syncGate = new(1, 1);

    RemoteEconomySnapshotResponse currentSnapshot;
    bool disposed;

    public RemoteEconomySnapshotResponse CurrentSnapshot => currentSnapshot;

    public RemoteEconomySyncService(ProjectSBackendSettings settings)
        : this(new RemotePlayerDataStore(
            settings ?? throw new ArgumentNullException(nameof(settings))))
    {
    }

    // Public for deterministic editor tests that supply an in-memory API.
    public RemoteEconomySyncService(IRemoteEconomyDataStore remoteDataStore)
    {
        this.remoteDataStore = remoteDataStore
            ?? throw new ArgumentNullException(nameof(remoteDataStore));
        ownedRemoteDataStore = remoteDataStore as IDisposable;
    }

    public async Task<RemoteEconomySyncResult> InitializeAsync(
        CurrencyData localWallet,
        RemoteLegacyRuneMigration localRunes,
        CancellationToken cancellationToken = default)
    {
        if (localWallet == null)
        {
            throw new ArgumentNullException(nameof(localWallet));
        }

        if (localRunes == null)
        {
            throw new ArgumentNullException(nameof(localRunes));
        }

        ThrowIfDisposed();
        await syncGate.WaitAsync(cancellationToken);
        try
        {
            bool migrated = false;
            bool replayed = false;
            await RefreshSnapshotAsync(cancellationToken);
            string playerId = GetPlayerId(currentSnapshot);

            PendingRemoteEconomyCommand pending = RemoteEconomyCommandOutbox.Load(playerId);
            if (pending != null)
            {
                RemoteEconomyCommandResponse pendingResponse = await ExecutePersistedCommandAsync(
                    playerId,
                    pending,
                    cancellationToken);
                replayed |= pendingResponse.replayed;
                RemoteEconomyCommandOutbox.Clear(playerId);
                migrated = true;
            }

            if (!RemoteEconomyProjection.IsWalletMigrationComplete(currentSnapshot.wallet))
            {
                if (currentSnapshot.wallet != null)
                {
                    throw new InvalidOperationException(
                        "The server wallet uses an unresolved migration version. Automatic overwrite is blocked.");
                }

                PendingRemoteEconomyCommand walletMigration = CreateCommand(
                    RemoteEconomyCommandNames.MigrateLegacyWalletV1,
                    expectedProfileVersion: 0,
                    expectedWalletVersion: 0,
                    expectedRuneVersion: 0,
                    new RemoteEconomyCommandPayload
                    {
                        gold = Math.Max(0, localWallet.gold),
                        gem = Math.Max(0, localWallet.gem)
                    });
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    walletMigration,
                    cancellationToken);
                replayed |= response.replayed;
                migrated = true;
            }

            if (!RemoteEconomyProjection.IsRuneMigrationComplete(currentSnapshot.runes))
            {
                bool runeMigrationApplied = await ContinueRuneMigrationAsync(
                    playerId,
                    localRunes,
                    cancellationToken);
                migrated |= runeMigrationApplied;
            }

            return new RemoteEconomySyncResult(
                migrated ? RemoteEconomySyncStatus.Migrated : RemoteEconomySyncStatus.Ready,
                currentSnapshot,
                replayed);
        }
        catch (RemotePlayerApiException exception)
            when (string.Equals(exception.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal))
        {
            await RefreshSnapshotAsync(cancellationToken);
            string playerId = GetPlayerId(currentSnapshot);
            RemoteEconomyCommandOutbox.Clear(playerId);
            return new RemoteEconomySyncResult(
                RemoteEconomySyncStatus.RevisionConflict,
                currentSnapshot,
                false);
        }
        finally
        {
            syncGate.Release();
        }
    }

    public Task<RemoteEconomyCommandResult> RenameProfileAsync(
        string displayName,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.RenameProfile,
            payload => payload.displayName = displayName,
            needsProfileVersion: true,
            needsWalletVersion: true,
            needsRuneVersion: false,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> SellRuneAsync(
        string ownedRuneId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.SellRune,
            payload => payload.ownedRuneId = ownedRuneId,
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsRuneVersion: true,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> EquipRuneAsync(
        string ownedRuneId,
        string heroId,
        int slotIndex,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.EquipRune,
            payload =>
            {
                payload.ownedRuneId = ownedRuneId;
                payload.heroId = heroId;
                payload.slotIndex = slotIndex;
            },
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsRuneVersion: true,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> UnequipRuneAsync(
        string heroId,
        int slotIndex,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.UnequipRune,
            payload =>
            {
                payload.heroId = heroId;
                payload.slotIndex = slotIndex;
            },
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsRuneVersion: true,
            cancellationToken);
    }

    async Task<RemoteEconomyCommandResult> ExecuteUserCommandAsync(
        string commandName,
        Action<RemoteEconomyCommandPayload> configurePayload,
        bool needsProfileVersion,
        bool needsWalletVersion,
        bool needsRuneVersion,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await syncGate.WaitAsync(cancellationToken);
        try
        {
            await RefreshSnapshotAsync(cancellationToken);
            string playerId = GetPlayerId(currentSnapshot);

            PendingRemoteEconomyCommand existing = RemoteEconomyCommandOutbox.Load(playerId);
            if (existing != null)
            {
                try
                {
                    await ExecutePersistedCommandAsync(playerId, existing, cancellationToken);
                    RemoteEconomyCommandOutbox.Clear(playerId);
                }
                catch (RemotePlayerApiException exception) when (!IsRetryable(exception))
                {
                    await RefreshSnapshotAsync(cancellationToken);
                    RemoteEconomyCommandOutbox.Clear(playerId);
                    return RemoteEconomyCommandResult.Failure(exception.ErrorCode, currentSnapshot);
                }
            }

            EnsureMigrationsComplete(currentSnapshot);
            RemoteEconomyCommandPayload payload = new();
            configurePayload?.Invoke(payload);
            PendingRemoteEconomyCommand command = CreateCommand(
                commandName,
                needsProfileVersion ? currentSnapshot.profileState.version : 0,
                needsWalletVersion ? currentSnapshot.wallet.version : 0,
                needsRuneVersion ? currentSnapshot.runes.version : 0,
                payload);

            try
            {
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    command,
                    cancellationToken);
                return RemoteEconomyCommandResult.Success(currentSnapshot, response.replayed);
            }
            catch (RemotePlayerApiException exception) when (!IsRetryable(exception))
            {
                await RefreshSnapshotAsync(cancellationToken);
                RemoteEconomyCommandOutbox.Clear(playerId);
                return RemoteEconomyCommandResult.Failure(exception.ErrorCode, currentSnapshot);
            }
        }
        catch (RemotePlayerApiException exception)
            when (string.Equals(exception.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal))
        {
            await RefreshSnapshotAsync(cancellationToken);
            string playerId = GetPlayerId(currentSnapshot);
            RemoteEconomyCommandOutbox.Clear(playerId);
            return RemoteEconomyCommandResult.Failure(exception.ErrorCode, currentSnapshot);
        }
        finally
        {
            syncGate.Release();
        }
    }

    async Task<bool> ContinueRuneMigrationAsync(
        string playerId,
        RemoteLegacyRuneMigration localRunes,
        CancellationToken cancellationToken)
    {
        bool didMutate = false;
        if (currentSnapshot.runes == null)
        {
            PendingRemoteEconomyCommand begin = CreateCommand(
                RemoteEconomyCommandNames.BeginLegacyRunesMigrationV1,
                expectedProfileVersion: 0,
                expectedWalletVersion: 0,
                expectedRuneVersion: 0,
                new RemoteEconomyCommandPayload
                {
                    expectedRuneCount = localRunes.RuneInstances.Length,
                    sourceFingerprint = localRunes.SourceFingerprint,
                    heroEligibility = localRunes.HeroEligibility
                });
            await PersistAndExecuteAsync(playerId, begin, cancellationToken);
            didMutate = true;
        }

        EnsureCompatibleRuneMigration(currentSnapshot.runes, localRunes);
        HashSet<string> uploadedRuneIds = new(StringComparer.Ordinal);
        if (currentSnapshot.runeInstances != null)
        {
            foreach (RemoteRuneInstance remoteRune in currentSnapshot.runeInstances)
            {
                if (remoteRune != null && !string.IsNullOrWhiteSpace(remoteRune.ownedRuneId))
                {
                    uploadedRuneIds.Add(remoteRune.ownedRuneId);
                }
            }
        }

        List<RemoteRuneInstance> missing = new();
        foreach (RemoteRuneInstance localRune in localRunes.RuneInstances)
        {
            if (localRune != null && !uploadedRuneIds.Contains(localRune.ownedRuneId))
            {
                missing.Add(localRune);
            }
        }

        for (int offset = 0; offset < missing.Count; offset += RuneMigrationBatchSize)
        {
            int length = Math.Min(RuneMigrationBatchSize, missing.Count - offset);
            RemoteRuneInstance[] batch = new RemoteRuneInstance[length];
            missing.CopyTo(offset, batch, 0, length);
            PendingRemoteEconomyCommand upload = CreateCommand(
                RemoteEconomyCommandNames.UploadLegacyRunesBatchV1,
                expectedProfileVersion: 0,
                expectedWalletVersion: 0,
                expectedRuneVersion: currentSnapshot.runes.version,
                new RemoteEconomyCommandPayload
                {
                    migrationId = currentSnapshot.runes.migrationId,
                    runeInstances = batch
                });
            await PersistAndExecuteAsync(playerId, upload, cancellationToken);
            didMutate = true;
        }

        if (!RemoteEconomyProjection.IsRuneMigrationComplete(currentSnapshot.runes))
        {
            PendingRemoteEconomyCommand finalize = CreateCommand(
                RemoteEconomyCommandNames.FinalizeLegacyRunesMigrationV1,
                expectedProfileVersion: 0,
                expectedWalletVersion: 0,
                expectedRuneVersion: currentSnapshot.runes.version,
                new RemoteEconomyCommandPayload
                {
                    migrationId = currentSnapshot.runes.migrationId
                });
            await PersistAndExecuteAsync(playerId, finalize, cancellationToken);
            didMutate = true;
        }

        return didMutate;
    }

    async Task<RemoteEconomyCommandResponse> PersistAndExecuteAsync(
        string playerId,
        PendingRemoteEconomyCommand command,
        CancellationToken cancellationToken)
    {
        RemoteEconomyCommandOutbox.Save(playerId, command);
        RemoteEconomyCommandResponse result = await ExecutePersistedCommandAsync(
            playerId,
            command,
            cancellationToken);
        RemoteEconomyCommandOutbox.Clear(playerId);
        return result;
    }

    async Task<RemoteEconomyCommandResponse> ExecutePersistedCommandAsync(
        string playerId,
        PendingRemoteEconomyCommand command,
        CancellationToken cancellationToken)
    {
        RemoteEconomyCommandResponse response = await ExecuteWithRetriesAsync(command, cancellationToken);
        if (response == null
            || !string.Equals(response.requestId, command.requestId, StringComparison.Ordinal)
            || !string.Equals(response.command, command.command, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The economy API acknowledged a different command than the pending outbox entry.");
        }

        await RefreshSnapshotAsync(cancellationToken);
        if (!string.Equals(playerId, GetPlayerId(currentSnapshot), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The economy API changed the active player identity.");
        }

        return response;
    }

    async Task<RemoteEconomyCommandResponse> ExecuteWithRetriesAsync(
        PendingRemoteEconomyCommand command,
        CancellationToken cancellationToken)
    {
        Exception lastFailure = null;
        for (int attempt = 1; attempt <= MaxCommandAttempts; attempt++)
        {
            try
            {
                return await remoteDataStore.ExecuteEconomyCommandAsync(command, cancellationToken);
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
                if (attempt >= MaxCommandAttempts)
                {
                    break;
                }

                await Task.Delay(RetryDelayMilliseconds * attempt, cancellationToken);
            }
        }

        throw new InvalidOperationException(
            $"Remote economy command '{command.command}' failed after {MaxCommandAttempts} attempts.",
            lastFailure);
    }

    async Task RefreshSnapshotAsync(CancellationToken cancellationToken)
    {
        currentSnapshot = await remoteDataStore.LoadEconomyAsync(cancellationToken);
        if (currentSnapshot == null)
        {
            throw new InvalidOperationException("The economy API returned an empty snapshot.");
        }

        EnsureValidProfileState(currentSnapshot.profileState);
        currentSnapshot.runeInstances ??= Array.Empty<RemoteRuneInstance>();
    }

    static PendingRemoteEconomyCommand CreateCommand(
        string command,
        int expectedProfileVersion,
        int expectedWalletVersion,
        int expectedRuneVersion,
        RemoteEconomyCommandPayload payload)
    {
        return new PendingRemoteEconomyCommand
        {
            requestId = Guid.NewGuid().ToString("N"),
            command = command,
            expectedProfileVersion = expectedProfileVersion,
            expectedWalletVersion = expectedWalletVersion,
            expectedRuneVersion = expectedRuneVersion,
            payload = payload ?? throw new ArgumentNullException(nameof(payload))
        };
    }

    static void EnsureMigrationsComplete(RemoteEconomySnapshotResponse snapshot)
    {
        if (!RemoteUserProfileProjection.IsMigrationComplete(snapshot?.profileState))
        {
            throw new InvalidOperationException("Profile migration must complete before an economy command.");
        }

        if (!RemoteEconomyProjection.IsWalletMigrationComplete(snapshot.wallet))
        {
            throw new InvalidOperationException("Wallet migration must complete before an economy command.");
        }

        if (!RemoteEconomyProjection.IsRuneMigrationComplete(snapshot.runes))
        {
            throw new InvalidOperationException("Rune migration must complete before an economy command.");
        }
    }

    static void EnsureCompatibleRuneMigration(
        RemoteRuneState remoteRunes,
        RemoteLegacyRuneMigration localRunes)
    {
        if (remoteRunes == null
            || !string.Equals(remoteRunes.migrationStatus, "UPLOADING", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(remoteRunes.migrationId))
        {
            throw new InvalidOperationException("The server rune migration is not resumable.");
        }

        if (!string.Equals(remoteRunes.sourceFingerprint, localRunes.SourceFingerprint, StringComparison.Ordinal)
            || remoteRunes.expectedCount != localRunes.RuneInstances.Length)
        {
            throw new InvalidOperationException(
                "The local rune cache differs from the in-progress server migration. Automatic overwrite is blocked.");
        }
    }

    static bool IsRetryable(RemotePlayerApiException exception)
    {
        return exception != null
            && (exception.StatusCode == 0
                || exception.StatusCode == 408
                || exception.StatusCode == 429
                || exception.StatusCode >= 500
                || string.Equals(exception.ErrorCode, "RETRY_LATER", StringComparison.Ordinal));
    }

    static string GetPlayerId(RemoteEconomySnapshotResponse snapshot)
    {
        EnsureValidProfileState(snapshot?.profileState);
        return snapshot.profileState.playerId;
    }

    static void EnsureValidProfileState(RemotePlayerState state)
    {
        if (state == null || string.IsNullOrWhiteSpace(state.playerId) || state.version < 1)
        {
            throw new InvalidOperationException("The economy API returned an incomplete player state.");
        }
    }

    void ThrowIfDisposed()
    {
        if (disposed)
        {
            throw new ObjectDisposedException(nameof(RemoteEconomySyncService));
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
