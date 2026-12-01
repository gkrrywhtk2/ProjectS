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
    /// <summary>
    /// Rewards returned by the exact server command. This is intentionally
    /// separate from the refreshed snapshot so the result UI can show a
    /// completed run even after the active-run record has been cleared.
    /// </summary>
    public RemoteGrantedReward[] GrantedRewards { get; }
    public RemoteStageRun ActiveStageRun { get; }

    RemoteEconomyCommandResult(
        bool isSuccess,
        string errorCode,
        bool replayed,
        RemoteEconomySnapshotResponse snapshot,
        RemoteGrantedReward[] grantedRewards,
        RemoteStageRun activeStageRun)
    {
        IsSuccess = isSuccess;
        ErrorCode = errorCode;
        Replayed = replayed;
        Snapshot = snapshot;
        GrantedRewards = grantedRewards ?? Array.Empty<RemoteGrantedReward>();
        ActiveStageRun = activeStageRun;
    }

    public static RemoteEconomyCommandResult Success(
        RemoteEconomySnapshotResponse snapshot,
        bool replayed,
        RemoteGrantedReward[] grantedRewards = null,
        RemoteStageRun activeStageRun = null)
    {
        return new RemoteEconomyCommandResult(
            true,
            null,
            replayed,
            snapshot,
            grantedRewards,
            activeStageRun);
    }

    public static RemoteEconomyCommandResult Failure(
        string errorCode,
        RemoteEconomySnapshotResponse snapshot)
    {
        return new RemoteEconomyCommandResult(
            false,
            errorCode,
            false,
            snapshot,
            null,
            null);
    }
}

/// <summary>
/// Owns the one-time wallet/rune migration and the durable command boundary.
/// Every mutation is written to the local outbox before it reaches the API.
/// The server's signed command response is applied as an authoritative patch;
/// a full aggregate read is reserved for app start/resume, conflicts, and
/// recovery rather than added after every successful mutation.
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

    /// <summary>
    /// Performs the deliberately infrequent full read used when the app starts,
    /// returns from the background, resolves a conflict, or immediately before
    /// recovering an outbox entry. Successful commands use their response patch
    /// instead.
    /// </summary>
    public async Task<RemoteEconomySnapshotResponse> SynchronizeAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await syncGate.WaitAsync(cancellationToken);
        try
        {
            await RefreshSnapshotAsync(cancellationToken);
            return currentSnapshot;
        }
        finally
        {
            syncGate.Release();
        }
    }

    /// <summary>
    /// Accepts the full snapshot that was already fetched by the entry gate.
    /// A server-only player is initialized from this response rather than from
    /// any local migration source, and does not spend a second GET /economy.
    /// </summary>
    public RemoteEconomySyncResult AdoptServerBootstrapSnapshot(
        RemoteEconomySnapshotResponse snapshot)
    {
        ThrowIfDisposed();
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        EnsureStageMigrationsComplete(snapshot);
        EnsureBoxStateComplete(snapshot);
        EnsureResourceStateComplete(snapshot);
        snapshot.runeInstances ??= Array.Empty<RemoteRuneInstance>();
        currentSnapshot = snapshot;
        ServerBalanceCache.Apply(snapshot.balance);
        return new RemoteEconomySyncResult(RemoteEconomySyncStatus.Ready, currentSnapshot, false);
    }

    public async Task<RemoteEconomySyncResult> InitializeAsync(
        CurrencyData localWallet,
        RemoteLegacyHeroProgressMigration localHeroes,
        RemoteLegacyRuneMigration localRunes,
        CancellationToken cancellationToken = default)
    {
        return await InitializeAsync(
            localWallet,
            localHeroes,
            localRunes,
            localSkills: null,
            localStages: null,
            migrateSkills: false,
            migrateStages: false,
            cancellationToken);
    }

    /// <summary>
    /// Explicitly imports Skill and Stage after the already established
    /// profile/wallet/hero/rune boundary. The booleans are rollout controls:
    /// callers never upload either aggregate merely because local JSON exists.
    /// </summary>
    public async Task<RemoteEconomySyncResult> InitializeAsync(
        CurrencyData localWallet,
        RemoteLegacyHeroProgressMigration localHeroes,
        RemoteLegacyRuneMigration localRunes,
        RemoteLegacySkillProgressMigration localSkills,
        RemoteLegacyStageProgressMigration localStages,
        bool migrateSkills,
        bool migrateStages,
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

        if (localHeroes == null)
        {
            throw new ArgumentNullException(nameof(localHeroes));
        }

        if (migrateSkills && localSkills == null)
        {
            throw new ArgumentNullException(nameof(localSkills));
        }

        if (migrateStages && localStages == null)
        {
            throw new ArgumentNullException(nameof(localStages));
        }

        if (migrateStages && !migrateSkills)
        {
            throw new InvalidOperationException(
                "Stage migration requires the explicit Skill migration boundary.");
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
                // A negative balance is a server-owned refund debt, not a
                // legacy local balance that may be migrated as zero.
                if (localWallet.gem < 0)
                    throw new InvalidOperationException("A negative gem balance requires authoritative wallet recovery.");
                if (currentSnapshot.wallet != null)
                {
                    throw new InvalidOperationException(
                        "The server wallet uses an unresolved migration version " +
                        $"('{currentSnapshot.wallet.migrationVersion ?? "<null>"}'). Automatic overwrite is blocked.");
                }

                PendingRemoteEconomyCommand walletMigration = CreateCommand(
                    RemoteEconomyCommandNames.MigrateLegacyWalletV1,
                    expectedProfileVersion: 0,
                    expectedWalletVersion: 0,
                    expectedHeroVersion: 0,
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

            if (!RemoteEconomyProjection.IsHeroMigrationComplete(currentSnapshot.heroes))
            {
                if (currentSnapshot.heroes != null)
                {
                    throw new InvalidOperationException(
                        "The server hero progress uses an unresolved migration version. Automatic overwrite is blocked.");
                }

                PendingRemoteEconomyCommand heroMigration = CreateCommand(
                    RemoteEconomyCommandNames.MigrateLegacyHeroProgressV1,
                    expectedProfileVersion: 0,
                    expectedWalletVersion: 0,
                    expectedHeroVersion: 0,
                    expectedRuneVersion: 0,
                    new RemoteEconomyCommandPayload
                    {
                        selectedHeroId = localHeroes.SelectedHeroId,
                        heroProgress = localHeroes.Heroes
                    });
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    heroMigration,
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

            if (migrateSkills && !RemoteEconomyProjection.IsSkillMigrationComplete(currentSnapshot.skills))
            {
                if (currentSnapshot.skills != null)
                {
                    throw new InvalidOperationException(
                        "The server skill progress uses an unresolved migration version. Automatic overwrite is blocked.");
                }

                PendingRemoteEconomyCommand skillMigration = CreateCommand(
                    RemoteEconomyCommandNames.MigrateLegacySkillsV1,
                    expectedProfileVersion: 0,
                    expectedWalletVersion: 0,
                    expectedHeroVersion: 0,
                    expectedRuneVersion: 0,
                    new RemoteEconomyCommandPayload
                    {
                        skillProgress = localSkills.Skills
                    },
                    expectedSkillVersion: 0);
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    skillMigration,
                    cancellationToken);
                replayed |= response.replayed;
                migrated = true;
            }

            if (migrateStages && !RemoteEconomyProjection.IsStageMigrationComplete(currentSnapshot.stages))
            {
                if (currentSnapshot.stages != null)
                {
                    throw new InvalidOperationException(
                        "The server stage progress uses an unresolved migration version. Automatic overwrite is blocked.");
                }

                PendingRemoteEconomyCommand stageMigration = CreateCommand(
                    RemoteEconomyCommandNames.MigrateLegacyStageProgressV1,
                    expectedProfileVersion: 0,
                    expectedWalletVersion: 0,
                    expectedHeroVersion: 0,
                    expectedRuneVersion: 0,
                    new RemoteEconomyCommandPayload
                    {
                        stageProgress = localStages.Stages
                    },
                    expectedSkillVersion: currentSnapshot.skills.version,
                    expectedStageVersion: 0);
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    stageMigration,
                    cancellationToken);
                replayed |= response.replayed;
                migrated = true;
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
            needsHeroVersion: false,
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
            needsHeroVersion: false,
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
            needsHeroVersion: false,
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
            needsHeroVersion: false,
            needsRuneVersion: true,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> PurchaseHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.PurchaseHero,
            payload => payload.heroId = heroId,
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsHeroVersion: true,
            needsRuneVersion: false,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> UpgradeHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.UpgradeHero,
            payload => payload.heroId = heroId,
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsHeroVersion: true,
            needsRuneVersion: false,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> SelectHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.SelectHero,
            payload => payload.heroId = heroId,
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsHeroVersion: true,
            needsRuneVersion: false,
            cancellationToken);
    }

    public Task<RemoteEconomyCommandResult> UpgradeBoxAsync(
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.UpgradeBox,
            configurePayload: null,
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsBoxVersion: true,
            requiresBoxState: true);
    }

    public Task<RemoteEconomyCommandResult> SelectBoxSkinAsync(
        string skinId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.SelectBoxSkin,
            payload => payload.boxSkinId = skinId,
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsBoxVersion: true,
            requiresBoxState: true);
    }

    public Task<RemoteEconomyCommandResult> StartStageRunAsync(
        int stageNumber,
        int stageLevel,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.StartStageRun,
            payload =>
            {
                payload.stageNumber = stageNumber;
                payload.stageLevel = stageLevel;
            },
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsSkillVersion: false,
            needsStageVersion: true,
            requiresStageMigrations: true);
    }

    public Task<RemoteEconomyCommandResult> CompleteStageAsync(
        string runId,
        int healthPermille,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.CompleteStage,
            payload =>
            {
                payload.runId = runId;
                payload.healthPermille = healthPermille;
            },
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsSkillVersion: true,
            needsStageVersion: true,
            requiresStageMigrations: true,
            needsBoxVersion: true,
            requiresBoxState: true,
            needsResourceVersion: true,
            requiresResourceState: true);
    }

    public Task<RemoteEconomyCommandResult> AbandonStageRunAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.AbandonStageRun,
            payload => payload.runId = runId,
            needsProfileVersion: false,
            needsWalletVersion: false,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsSkillVersion: false,
            needsStageVersion: true,
            requiresStageMigrations: true);
    }

    public Task<RemoteEconomyCommandResult> ClaimStageRewardAsync(
        int stageNumber,
        int stageLevel,
        int boxIndex,
        CancellationToken cancellationToken = default)
    {
        return ExecuteUserCommandAsync(
            RemoteEconomyCommandNames.ClaimStageReward,
            payload =>
            {
                payload.stageNumber = stageNumber;
                payload.stageLevel = stageLevel;
                payload.boxIndex = boxIndex;
            },
            needsProfileVersion: false,
            needsWalletVersion: true,
            needsHeroVersion: false,
            needsRuneVersion: false,
            cancellationToken,
            needsSkillVersion: true,
            needsStageVersion: true,
            requiresStageMigrations: true,
            needsResourceVersion: true,
            requiresResourceState: true);
    }

    async Task<RemoteEconomyCommandResult> ExecuteUserCommandAsync(
        string commandName,
        Action<RemoteEconomyCommandPayload> configurePayload,
        bool needsProfileVersion,
        bool needsWalletVersion,
        bool needsHeroVersion,
        bool needsRuneVersion,
        CancellationToken cancellationToken,
        bool needsSkillVersion = false,
        bool needsStageVersion = false,
        bool requiresStageMigrations = false,
        bool needsBoxVersion = false,
        bool requiresBoxState = false,
        bool needsResourceVersion = false,
        bool requiresResourceState = false)
    {
        ThrowIfDisposed();
        await syncGate.WaitAsync(cancellationToken);
        try
        {
            EnsureCurrentSnapshot();
            string playerId = GetPlayerId(currentSnapshot);

            PendingRemoteEconomyCommand existing = RemoteEconomyCommandOutbox.Load(playerId);
            if (existing != null)
            {
                // A persisted request may have been committed just before the
                // app lost its response, or another device may have changed
                // its optimistic versions. Recovery is one of the explicit
                // full-sync boundaries; ordinary new commands are not.
                await RefreshSnapshotAsync(cancellationToken);
                string synchronizedPlayerId = GetPlayerId(currentSnapshot);
                if (!string.Equals(playerId, synchronizedPlayerId, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The economy API changed the active player identity during outbox recovery.");
                }

                existing = RemoteEconomyCommandOutbox.Load(playerId);
            }

            if (existing != null)
            {
                try
                {
                    await ExecutePersistedCommandAsync(playerId, existing, cancellationToken);
                    RemoteEconomyCommandOutbox.Clear(playerId);
                }
                catch (RemotePlayerApiException exception) when (!IsRetryable(exception))
                {
                    RemoteEconomyCommandOutbox.Clear(playerId);
                    if (IsRevisionConflict(exception))
                    {
                        await RefreshSnapshotAsync(cancellationToken);
                    }

                    return RemoteEconomyCommandResult.Failure(exception.ErrorCode, currentSnapshot);
                }
            }

            if (requiresStageMigrations)
            {
                EnsureStageMigrationsComplete(currentSnapshot);
            }
            else
            {
                EnsureMigrationsComplete(currentSnapshot);
            }

            if (requiresBoxState)
            {
                EnsureBoxStateComplete(currentSnapshot);
            }

            if (requiresResourceState)
            {
                EnsureResourceStateComplete(currentSnapshot);
            }
            RemoteEconomyCommandPayload payload = new();
            configurePayload?.Invoke(payload);
            PendingRemoteEconomyCommand command = CreateCommand(
                commandName,
                needsProfileVersion ? currentSnapshot.profileState.version : 0,
                needsWalletVersion ? currentSnapshot.wallet.version : 0,
                needsHeroVersion ? currentSnapshot.heroes.version : 0,
                needsRuneVersion ? currentSnapshot.runes.version : 0,
                payload,
                needsSkillVersion ? currentSnapshot.skills.version : 0,
                needsStageVersion ? currentSnapshot.stages.version : 0,
                needsBoxVersion ? currentSnapshot.box.version : 0,
                needsResourceVersion ? currentSnapshot.resources.version : 0);

            try
            {
                RemoteEconomyCommandResponse response = await PersistAndExecuteAsync(
                    playerId,
                    command,
                    cancellationToken);
                return RemoteEconomyCommandResult.Success(
                    currentSnapshot,
                    response.replayed,
                    response.grantedRewards,
                    // The response patch is authoritative for this command.
                    // A later app-resume or revision conflict performs the
                    // complete read that can observe another device's change.
                    currentSnapshot.activeStageRun);
            }
            catch (RemotePlayerApiException exception) when (!IsRetryable(exception))
            {
                RemoteEconomyCommandOutbox.Clear(playerId);
                if (IsRevisionConflict(exception))
                {
                    await RefreshSnapshotAsync(cancellationToken);
                }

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
                expectedHeroVersion: 0,
                expectedRuneVersion: 0,
                    new RemoteEconomyCommandPayload
                    {
                        expectedRuneCount = localRunes.RuneInstances.Length,
                        sourceFingerprint = localRunes.SourceFingerprint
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
                expectedHeroVersion: 0,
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
                expectedHeroVersion: 0,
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

        ApplyAuthoritativePatch(command, response);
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
        int attempts = remoteDataStore is RemotePlayerDataStore ? 1 : MaxCommandAttempts;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                return await remoteDataStore.ExecuteEconomyCommandAsync(
                    command,
                    attempt,
                    cancellationToken);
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

                await Task.Delay(RetryDelayMilliseconds * attempt, cancellationToken);
            }
        }

        throw new InvalidOperationException(
            $"Remote economy command '{command.command}' failed after {attempts} attempts.",
            lastFailure);
    }

    void EnsureCurrentSnapshot()
    {
        if (currentSnapshot == null)
        {
            throw new InvalidOperationException(
                "An economy snapshot is required before sending a command. Initialize or synchronize first.");
        }

        EnsureValidProfileState(currentSnapshot.profileState);
        currentSnapshot.runeInstances ??= Array.Empty<RemoteRuneInstance>();
    }

    void ApplyAuthoritativePatch(
        PendingRemoteEconomyCommand command,
        RemoteEconomyCommandResponse response)
    {
        EnsureCurrentSnapshot();
        if (command == null || response == null)
        {
            throw new ArgumentNullException(command == null ? nameof(command) : nameof(response));
        }

        EnsureRequiredAggregatePatches(command.command, response);

        if (response.includesProfileState)
        {
            if (response.profileState == null)
            {
                throw new InvalidOperationException("The server returned an empty profile-state patch.");
            }

            EnsureValidProfileState(response.profileState);
            currentSnapshot.profileState = response.profileState;
        }

        if (!string.IsNullOrWhiteSpace(response.contentVersion))
        {
            currentSnapshot.contentVersion = response.contentVersion;
        }

        ServerBalanceCache.Apply(response.balance);

        if (!string.IsNullOrWhiteSpace(response.heroContentVersion))
        {
            currentSnapshot.heroContentVersion = response.heroContentVersion;
        }

        if (!string.IsNullOrWhiteSpace(response.skillContentVersion))
        {
            currentSnapshot.skillContentVersion = response.skillContentVersion;
        }

        if (!string.IsNullOrWhiteSpace(response.stageContentVersion))
        {
            currentSnapshot.stageContentVersion = response.stageContentVersion;
        }

        if (!string.IsNullOrWhiteSpace(response.boxContentVersion))
        {
            currentSnapshot.boxContentVersion = response.boxContentVersion;
        }

        if (response.includesWallet)
        {
            if (response.wallet == null)
            {
                throw new InvalidOperationException("The server returned an empty wallet patch.");
            }

            currentSnapshot.wallet = response.wallet;
        }

        if (response.includesResources)
        {
            if (!RemoteEconomyProjection.IsResourceStateComplete(response.resources))
            {
                throw new InvalidOperationException("The server returned an incomplete resource-state patch.");
            }

            currentSnapshot.resources = response.resources;
        }

        if (response.includesHeroes)
        {
            if (response.heroes == null)
            {
                throw new InvalidOperationException("The server returned an empty hero-state patch.");
            }

            currentSnapshot.heroes = response.heroes;
        }

        if (response.includesSkills)
        {
            if (response.skills == null)
            {
                throw new InvalidOperationException("The server returned an empty skill-state patch.");
            }

            currentSnapshot.skills = response.skills;
        }

        if (response.includesStages)
        {
            if (response.stages == null)
            {
                throw new InvalidOperationException("The server returned an empty stage-state patch.");
            }

            currentSnapshot.stages = response.stages;
        }

        if (response.includesBox)
        {
            if (response.box == null)
            {
                throw new InvalidOperationException("The server returned an empty Box-state patch.");
            }

            if (!RemoteEconomyProjection.IsBoxStateComplete(response.box))
            {
                throw new InvalidOperationException("The server returned an incomplete Box-state patch.");
            }

            currentSnapshot.box = response.box;
        }

        if (response.includesRunes)
        {
            if (response.runes == null)
            {
                throw new InvalidOperationException("The server returned an empty rune-state patch.");
            }

            currentSnapshot.runes = response.runes;
        }

        if (RequiresActiveStageRunPatch(command.command) && !response.includesActiveStageRun)
        {
            throw new InvalidOperationException(
                $"The server response for '{command.command}' did not include its active-stage-run patch.");
        }

        if (response.includesActiveStageRun)
        {
            // JsonUtility can deserialize a JSON null nested object as an
            // empty serializable instance. The presence flag says that this
            // command owns the field; an empty run is therefore a deliberate
            // clear rather than a stale value to retain.
            bool clearsActiveStageRun = IsAbsentStageRun(response.activeStageRun);
            if (string.Equals(command.command, RemoteEconomyCommandNames.StartStageRun, StringComparison.Ordinal)
                && clearsActiveStageRun)
            {
                throw new InvalidOperationException("The server did not return the newly started stage run.");
            }

            currentSnapshot.activeStageRun = clearsActiveStageRun
                ? null
                : response.activeStageRun;
        }

        if (RequiresRuneInstancePatch(command.command) && !response.includesRuneInstancePatch)
        {
            throw new InvalidOperationException(
                $"The server response for '{command.command}' did not include its rune-instance patch.");
        }

        if (response.includesRuneInstancePatch)
        {
            ApplyRuneInstancePatch(
                currentSnapshot,
                response.runeInstanceUpserts,
                response.runeInstanceRemovals);
        }

        currentSnapshot.runeInstances ??= Array.Empty<RemoteRuneInstance>();
        EnsureValidProfileState(currentSnapshot.profileState);
    }

    static bool RequiresActiveStageRunPatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.StartStageRun, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.AbandonStageRun, StringComparison.Ordinal);
    }

    static void EnsureRequiredAggregatePatches(
        string command,
        RemoteEconomyCommandResponse response)
    {
        EnsureRequiredAggregatePatch(
            command,
            "profile-state",
            RequiresProfileStatePatch(command),
            response.includesProfileState);
        EnsureRequiredAggregatePatch(
            command,
            "wallet",
            RequiresWalletPatch(command),
            response.includesWallet);
        EnsureRequiredAggregatePatch(
            command,
            "resource-state",
            RequiresResourcePatch(command),
            response.includesResources);
        EnsureRequiredAggregatePatch(
            command,
            "hero-state",
            RequiresHeroPatch(command),
            response.includesHeroes);
        EnsureRequiredAggregatePatch(
            command,
            "skill-state",
            RequiresSkillPatch(command),
            response.includesSkills);
        EnsureRequiredAggregatePatch(
            command,
            "stage-state",
            RequiresStagePatch(command),
            response.includesStages);
        EnsureRequiredAggregatePatch(
            command,
            "box-state",
            RequiresBoxPatch(command),
            response.includesBox);
        EnsureRequiredAggregatePatch(
            command,
            "rune-state",
            RequiresRunePatch(command),
            response.includesRunes);
    }

    static void EnsureRequiredAggregatePatch(
        string command,
        string aggregateName,
        bool required,
        bool included)
    {
        if (required && !included)
        {
            throw new InvalidOperationException(
                $"The server response for '{command}' did not include its {aggregateName} patch.");
        }
    }

    static bool RequiresProfileStatePatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.RenameProfile, StringComparison.Ordinal);
    }

    static bool RequiresWalletPatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.MigrateLegacyWalletV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.RenameProfile, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.PurchaseHero, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UpgradeHero, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.SellRune, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UpgradeBox, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.ClaimStageReward, StringComparison.Ordinal);
    }

    static bool RequiresHeroPatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.MigrateLegacyHeroProgressV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.PurchaseHero, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UpgradeHero, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.SelectHero, StringComparison.Ordinal);
    }

    static bool RequiresResourcePatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.ClaimStageReward, StringComparison.Ordinal);
    }

    static bool RequiresSkillPatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.MigrateLegacySkillsV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.ClaimStageReward, StringComparison.Ordinal);
    }

    static bool RequiresStagePatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.MigrateLegacyStageProgressV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.StartStageRun, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.ClaimStageReward, StringComparison.Ordinal);
    }

    static bool RequiresRunePatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.BeginLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UploadLegacyRunesBatchV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.FinalizeLegacyRunesMigrationV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.SellRune, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.EquipRune, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UnequipRune, StringComparison.Ordinal);
    }

    static bool RequiresBoxPatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.UpgradeBox, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.SelectBoxSkin, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.CompleteStage, StringComparison.Ordinal);
    }

    static bool RequiresRuneInstancePatch(string command)
    {
        return string.Equals(command, RemoteEconomyCommandNames.UploadLegacyRunesBatchV1, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.SellRune, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.EquipRune, StringComparison.Ordinal)
            || string.Equals(command, RemoteEconomyCommandNames.UnequipRune, StringComparison.Ordinal);
    }

    static bool IsRevisionConflict(RemotePlayerApiException exception)
    {
        return exception != null
            && string.Equals(
                exception.ErrorCode,
                "STATE_REVISION_CONFLICT",
                StringComparison.Ordinal);
    }

    static void ApplyRuneInstancePatch(
        RemoteEconomySnapshotResponse snapshot,
        IReadOnlyList<RemoteRuneInstance> upserts,
        IReadOnlyList<string> removals)
    {
        Dictionary<string, RemoteRuneInstance> byOwnedRuneId = new(StringComparer.Ordinal);
        if (snapshot.runeInstances != null)
        {
            foreach (RemoteRuneInstance rune in snapshot.runeInstances)
            {
                if (rune != null && !string.IsNullOrWhiteSpace(rune.ownedRuneId))
                {
                    byOwnedRuneId[rune.ownedRuneId.Trim()] = rune;
                }
            }
        }

        if (removals != null)
        {
            foreach (string ownedRuneId in removals)
            {
                if (string.IsNullOrWhiteSpace(ownedRuneId))
                {
                    throw new InvalidOperationException("The server returned an empty rune removal ID.");
                }

                byOwnedRuneId.Remove(ownedRuneId.Trim());
            }
        }

        if (upserts != null)
        {
            foreach (RemoteRuneInstance rune in upserts)
            {
                if (rune == null || string.IsNullOrWhiteSpace(rune.ownedRuneId))
                {
                    throw new InvalidOperationException("The server returned an invalid rune upsert.");
                }

                byOwnedRuneId[rune.ownedRuneId.Trim()] = rune;
            }
        }

        List<RemoteRuneInstance> merged = new(byOwnedRuneId.Values);
        merged.Sort((left, right) => string.CompareOrdinal(left.ownedRuneId, right.ownedRuneId));
        snapshot.runeInstances = merged.ToArray();
    }

    async Task RefreshSnapshotAsync(CancellationToken cancellationToken)
    {
        currentSnapshot = await remoteDataStore.LoadEconomyAsync(cancellationToken);
        if (currentSnapshot == null)
        {
            throw new InvalidOperationException("The economy API returned an empty snapshot.");
        }

        ServerBalanceCache.Apply(currentSnapshot.balance);
        EnsureValidProfileState(currentSnapshot.profileState);
        // JsonUtility has historically represented a JSON `null` nested
        // serializable object as a default instance on some Unity runtimes.
        // The API uses null to mean "aggregate not migrated yet"; normalize
        // that wire representation before making an overwrite decision.
        if (IsAbsentWalletAggregate(currentSnapshot.wallet))
        {
            currentSnapshot.wallet = null;
        }

        if (IsAbsentResourceAggregate(currentSnapshot.resources))
        {
            currentSnapshot.resources = null;
        }

        if (IsAbsentHeroAggregate(currentSnapshot.heroes))
        {
            currentSnapshot.heroes = null;
        }

        if (IsAbsentRuneAggregate(currentSnapshot.runes))
        {
            currentSnapshot.runes = null;
        }

        if (IsAbsentSkillAggregate(currentSnapshot.skills))
        {
            currentSnapshot.skills = null;
        }

        if (IsAbsentStageAggregate(currentSnapshot.stages))
        {
            currentSnapshot.stages = null;
        }

        if (IsAbsentBoxAggregate(currentSnapshot.box))
        {
            currentSnapshot.box = null;
        }

        if (IsAbsentStageRun(currentSnapshot.activeStageRun))
        {
            currentSnapshot.activeStageRun = null;
        }

        currentSnapshot.runeInstances ??= Array.Empty<RemoteRuneInstance>();
    }

    static bool IsAbsentWalletAggregate(RemoteWalletState wallet)
    {
        return wallet != null
            && wallet.version < 1
            && string.IsNullOrWhiteSpace(wallet.migrationVersion)
            && wallet.gold == 0
            && wallet.gem == 0;
    }

    static bool IsAbsentResourceAggregate(RemoteResourceState resources)
    {
        return resources != null
            && resources.version < 1
            && string.IsNullOrWhiteSpace(resources.migrationVersion)
            && resources.normalKey == 0
            && resources.epicKey == 0
            && resources.dungeonKey == 0
            && resources.energy == 0
            && resources.maxEnergy == 0
            && resources.energyRecoverySeconds == 0;
    }

    static bool IsAbsentHeroAggregate(RemoteHeroState heroes)
    {
        return heroes != null
            && heroes.version < 1
            && string.IsNullOrWhiteSpace(heroes.migrationVersion)
            && string.IsNullOrWhiteSpace(heroes.contentVersion)
            && string.IsNullOrWhiteSpace(heroes.selectedHeroId)
            && (heroes.heroes == null || heroes.heroes.Length == 0);
    }

    static bool IsAbsentRuneAggregate(RemoteRuneState runes)
    {
        return runes != null
            && runes.version < 1
            && string.IsNullOrWhiteSpace(runes.migrationVersion)
            && string.IsNullOrWhiteSpace(runes.migrationStatus)
            && string.IsNullOrWhiteSpace(runes.migrationId)
            && runes.totalCount == 0;
    }

    static bool IsAbsentSkillAggregate(RemoteSkillState skills)
    {
        return skills != null
            && skills.version < 1
            && string.IsNullOrWhiteSpace(skills.migrationVersion)
            && string.IsNullOrWhiteSpace(skills.contentVersion)
            && (skills.skills == null || skills.skills.Length == 0);
    }

    static bool IsAbsentStageAggregate(RemoteStageState stages)
    {
        return stages != null
            && stages.version < 1
            && string.IsNullOrWhiteSpace(stages.migrationVersion)
            && string.IsNullOrWhiteSpace(stages.contentVersion)
            && (stages.stages == null || stages.stages.Length == 0);
    }

    static bool IsAbsentBoxAggregate(RemoteBoxState box)
    {
        return box != null
            && box.version < 1
            && string.IsNullOrWhiteSpace(box.migrationVersion)
            && string.IsNullOrWhiteSpace(box.contentVersion)
            && box.level == 0
            && string.IsNullOrWhiteSpace(box.selectedSkinId)
            && (box.skins == null || box.skins.Length == 0);
    }

    static bool IsAbsentStageRun(RemoteStageRun stageRun)
    {
        return stageRun == null || string.IsNullOrWhiteSpace(stageRun.runId);
    }

    PendingRemoteEconomyCommand CreateCommand(
        string command,
        int expectedProfileVersion,
        int expectedWalletVersion,
        int expectedHeroVersion,
        int expectedRuneVersion,
        RemoteEconomyCommandPayload payload,
        int expectedSkillVersion = 0,
        int expectedStageVersion = 0,
        int expectedBoxVersion = 0,
        int expectedResourceVersion = 0)
    {
        string contentVersion = GetContentVersionForCommand(command);
        if (RemoteEconomyCommandNames.RequiresContentVersion(command)
            && string.IsNullOrWhiteSpace(contentVersion))
        {
            throw new InvalidOperationException(
                "The economy API did not provide a content version for a content-versioned command.");
        }

        return new PendingRemoteEconomyCommand
        {
            requestId = Guid.NewGuid().ToString("N"),
            command = command,
            contentVersion = contentVersion,
            expectedProfileVersion = expectedProfileVersion,
            expectedWalletVersion = expectedWalletVersion,
            expectedHeroVersion = expectedHeroVersion,
            expectedSkillVersion = expectedSkillVersion,
            expectedStageVersion = expectedStageVersion,
            expectedBoxVersion = expectedBoxVersion,
            expectedResourceVersion = expectedResourceVersion,
            expectedRuneVersion = expectedRuneVersion,
            payload = payload ?? throw new ArgumentNullException(nameof(payload))
        };
    }

    string GetContentVersionForCommand(string command)
    {
        string contentVersion = null;
        if (RemoteEconomyCommandNames.RequiresHeroContentVersion(command))
        {
            contentVersion = currentSnapshot?.heroContentVersion;
        }
        else if (RemoteEconomyCommandNames.RequiresSkillContentVersion(command))
        {
            contentVersion = currentSnapshot?.skillContentVersion;
        }
        else if (RemoteEconomyCommandNames.RequiresStageContentVersion(command))
        {
            contentVersion = currentSnapshot?.stageContentVersion;
        }
        else if (RemoteEconomyCommandNames.RequiresBoxContentVersion(command))
        {
            contentVersion = currentSnapshot?.boxContentVersion;
        }

        // Backward-compatible with the deployed endpoint before domain-specific
        // content versions were introduced.
        return string.IsNullOrWhiteSpace(contentVersion)
            ? currentSnapshot?.contentVersion
            : contentVersion;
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

        if (!RemoteEconomyProjection.IsHeroMigrationComplete(snapshot.heroes))
        {
            throw new InvalidOperationException("Hero progress migration must complete before an economy command.");
        }

        if (!RemoteEconomyProjection.IsRuneMigrationComplete(snapshot.runes))
        {
            throw new InvalidOperationException("Rune migration must complete before an economy command.");
        }
    }

    static void EnsureStageMigrationsComplete(RemoteEconomySnapshotResponse snapshot)
    {
        EnsureMigrationsComplete(snapshot);
        if (!RemoteEconomyProjection.IsSkillMigrationComplete(snapshot?.skills))
        {
            throw new InvalidOperationException("Skill migration must complete before a stage command.");
        }

        if (!RemoteEconomyProjection.IsStageMigrationComplete(snapshot?.stages))
        {
            throw new InvalidOperationException("Stage migration must complete before a stage command.");
        }
    }

    static void EnsureBoxStateComplete(RemoteEconomySnapshotResponse snapshot)
    {
        if (!RemoteEconomyProjection.IsBoxStateComplete(snapshot?.box))
        {
            throw new InvalidOperationException("Box state must be available before this command.");
        }
    }

    static void EnsureResourceStateComplete(RemoteEconomySnapshotResponse snapshot)
    {
        if (!RemoteEconomyProjection.IsResourceStateComplete(snapshot?.resources))
        {
            throw new InvalidOperationException("Resource state must be available before this command.");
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
        if (IsServiceControlRejection(exception))
        {
            return false;
        }

        return exception != null
            && (exception.StatusCode == 0
                || exception.StatusCode == 408
                || exception.StatusCode == 429
                || exception.StatusCode >= 500
                || string.Equals(exception.ErrorCode, "RETRY_LATER", StringComparison.Ordinal));
    }

    static bool IsServiceControlRejection(RemotePlayerApiException exception)
    {
        return exception != null
            && (string.Equals(exception.ErrorCode, "CLIENT_UPDATE_REQUIRED", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "SERVICE_MAINTENANCE", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "SERVICE_READ_ONLY", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "SERVICE_CONTROL_UNAVAILABLE", StringComparison.Ordinal));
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
