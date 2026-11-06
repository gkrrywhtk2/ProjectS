using System;
using System.Threading;
using System.Threading.Tasks;

public sealed class RemoteServiceAccessException : Exception
{
    public RemoteServiceControl ServiceControl { get; }

    public RemoteServiceAccessException(RemoteServiceControl serviceControl)
        : base($"Game entry is blocked by service control: {serviceControl?.access ?? "UNAVAILABLE"}.")
    {
        ServiceControl = serviceControl;
    }
}

/// <summary>
/// A completed server handshake and its startup economy snapshot. No local
/// player JSON participates in this result.
/// </summary>
public sealed class RemoteGuestBootstrapResult
{
    public RemotePlayerBootstrapResponse Bootstrap { get; }
    public RemoteEconomySnapshotResponse EconomySnapshot { get; }
    public RemoteBootstrapServerStateValidation ServerStateValidation { get; }

    public RemoteGuestBootstrapResult(
        RemotePlayerBootstrapResponse bootstrap,
        RemoteEconomySnapshotResponse economySnapshot,
        RemoteBootstrapServerStateValidation serverStateValidation)
    {
        Bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        EconomySnapshot = economySnapshot ?? throw new ArgumentNullException(nameof(economySnapshot));
        ServerStateValidation = serverStateValidation
            ?? throw new ArgumentNullException(nameof(serverStateValidation));
    }

    public string ToLogMessage()
    {
        return $"[RemoteBootstrap] status={ServerStateValidation.Status}, " +
            $"serviceAccess={Bootstrap.serviceControl?.access}, " +
            $"serverOnlyStorage={ServerStateValidation.IsServerOnlyStorage}, " +
            $"serverStateCreated={Bootstrap.created}, " +
            $"newPlayerBaselineVersion={Bootstrap.state?.newPlayerBaselineVersion}, " +
            $"playerId={Bootstrap.state?.playerId}, " +
            $"walletVersion={EconomySnapshot.wallet?.version}, " +
            $"resourceVersion={EconomySnapshot.resources?.version}, " +
            $"heroVersion={EconomySnapshot.heroes?.version}, " +
            $"skillVersion={EconomySnapshot.skills?.version}, " +
            $"stageVersion={EconomySnapshot.stages?.version}, " +
            $"boxVersion={EconomySnapshot.box?.version}, " +
            $"runeVersion={EconomySnapshot.runes?.version}.";
    }
}

/// <summary>
/// Owns one guest data-store instance for a handshake attempt. It deliberately
/// performs no migration or local-cache mutation; a successful bootstrap only
/// establishes that this install can enter the server-backed game session.
/// </summary>
public sealed class RemoteGuestBootstrapService : IDisposable
{
    readonly IRemotePlayerDataStore remotePlayerDataStore;
    readonly IRemoteEconomyDataStore remoteEconomyDataStore;
    readonly RemoteSnapshotSaveOutbox snapshotSaveOutbox;
    readonly IDisposable ownedPlayerDataStore;
    readonly IDisposable ownedEconomyDataStore;

    public RemoteGuestBootstrapService(ProjectSBackendSettings settings)
        : this(new RemotePlayerDataStore(
            settings ?? throw new ArgumentNullException(nameof(settings))))
    {
    }

    public RemoteGuestBootstrapService(RemotePlayerDataStore remoteDataStore)
        : this(remoteDataStore, remoteDataStore)
    {
    }

    public RemoteGuestBootstrapService(
        IRemotePlayerDataStore remotePlayerDataStore,
        IRemoteEconomyDataStore remoteEconomyDataStore,
        RemoteSnapshotSaveOutbox snapshotSaveOutbox = null)
    {
        this.remotePlayerDataStore = remotePlayerDataStore
            ?? throw new ArgumentNullException(nameof(remotePlayerDataStore));
        this.remoteEconomyDataStore = remoteEconomyDataStore
            ?? throw new ArgumentNullException(nameof(remoteEconomyDataStore));
        this.snapshotSaveOutbox = snapshotSaveOutbox ?? new RemoteSnapshotSaveOutbox();
        ownedPlayerDataStore = remotePlayerDataStore as IDisposable;
        ownedEconomyDataStore = ReferenceEquals(remotePlayerDataStore, remoteEconomyDataStore)
            ? null
            : remoteEconomyDataStore as IDisposable;
    }

    internal async Task OpenGuestSessionAsync(ProjectSBackendSettings settings, CancellationToken token)
    {
        if (remotePlayerDataStore is not RemotePlayerDataStore store || settings.Environment != "dev") return;
        try
        {
            var reply = await store.SendWithdrawalAsync(new AccountWithdrawalRequest { action = "guest-sign-in" }, token);
            if (!string.IsNullOrEmpty(reply?.guestSession))
                GuestLoginSession.SaveGuestToken(settings.IdentityPoolId, reply.guestSession);
        }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "route_not_found"
            || (error.StatusCode == 403 && error.ResponseBody?.Contains("Missing Authentication Token") == true))
        {
            // A client can briefly reach the previous API deployment.
        }
    }

    public async Task<RemoteGuestBootstrapResult> HandshakeAsync(
        CancellationToken cancellationToken = default)
    {
        RemotePlayerBootstrapResponse remoteBootstrap = await remotePlayerDataStore
            .LoadBootstrapAsync(cancellationToken);
        if (remoteBootstrap?.serviceControl == null
            || !string.Equals(
                remoteBootstrap.serviceControl.access,
                RemoteServiceControl.AccessAllowed,
                StringComparison.Ordinal))
        {
            throw new RemoteServiceAccessException(remoteBootstrap?.serviceControl);
        }

        RemoteEconomySnapshotResponse economySnapshot = remoteBootstrap.economySnapshot;
        if (economySnapshot == null)
        {
            // Backward compatibility for a rolling deploy where the client can
            // briefly reach an older API that has not embedded the snapshot in
            // /bootstrap yet.
            economySnapshot = await remoteEconomyDataStore.LoadEconomyAsync(cancellationToken);
        }
        RemoteBootstrapServerStateValidation validation = RemoteBootstrapServerStateValidator.Validate(
            remoteBootstrap,
            economySnapshot);
        if (!validation.IsReady)
        {
            throw new InvalidOperationException(validation.FailureReason);
        }

        string playerId = remoteBootstrap.state?.playerId;
        if (snapshotSaveOutbox.LoadAll(playerId).Count > 0)
        {
            if (remoteEconomyDataStore is not IRemotePlayerSnapshotDataStore snapshotStore)
                throw new InvalidOperationException("A pending snapshot cannot be replayed by the bootstrap store.");

            RemoteSnapshotSaveService snapshotSaveService = new(snapshotStore, snapshotSaveOutbox);
            try
            {
                RemotePlayerSnapshotSaveResponse recovered = await snapshotSaveService.RecoverPendingAsync(
                    playerId, cancellationToken);
                economySnapshot = recovered.snapshot;
            }
            catch (RemoteSnapshotProgressionConflictException conflict)
            {
                // The obsolete upload was rejected, so resume from the fresh
                // progression snapshot without ever re-uploading local gold.
                economySnapshot = conflict.Snapshot;
                remoteBootstrap.state = economySnapshot.profileState;
            }
            validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, economySnapshot);
            if (!validation.IsReady)
                throw new InvalidOperationException(validation.FailureReason);
        }

        remoteBootstrap.economySnapshot = economySnapshot;
        return new RemoteGuestBootstrapResult(remoteBootstrap, economySnapshot, validation);
    }

    public Task<BossRankingResponse> LoadBossRankingAsync(CancellationToken cancellationToken = default)
    {
        // Reuse the authenticated store so preloading does not fetch Cognito
        // credentials a second time during startup.
        if (remotePlayerDataStore is not IRemoteBossRankingReader reader)
            throw new NotSupportedException("The bootstrap store cannot preload boss rankings.");
        return reader.LoadBossRankingAsync(cancellationToken);
    }

    public void Dispose()
    {
        ownedEconomyDataStore?.Dispose();
        ownedPlayerDataStore?.Dispose();
    }
}
