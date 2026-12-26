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
    readonly RemoteGooglePlayIapOutbox googlePlayIapOutbox;
    readonly RemoteAppleIapOutbox appleIapOutbox;
    readonly RemoteHeroTestPurchaseOutbox heroTestPurchaseOutbox;
    readonly RemoteEnergyTestPurchaseOutbox energyTestPurchaseOutbox;
    readonly IDisposable ownedPlayerDataStore;
    readonly IDisposable ownedEconomyDataStore;

    public RemoteGuestBootstrapService(ProjectSBackendSettings settings)
        : this(new RemotePlayerDataStore(
            settings ?? throw new ArgumentNullException(nameof(settings))))
    {
    }

    public RemoteGuestBootstrapService(RemotePlayerDataStore remoteDataStore)
        : this(remoteDataStore, remoteDataStore, null, new RemoteGooglePlayIapOutbox(), new RemoteHeroTestPurchaseOutbox(),
            new RemoteEnergyTestPurchaseOutbox(), new RemoteAppleIapOutbox())
    {
    }

    public RemoteGuestBootstrapService(
        IRemotePlayerDataStore remotePlayerDataStore,
        IRemoteEconomyDataStore remoteEconomyDataStore,
        RemoteSnapshotSaveOutbox snapshotSaveOutbox = null,
        RemoteGooglePlayIapOutbox googlePlayIapOutbox = null,
        RemoteHeroTestPurchaseOutbox heroTestPurchaseOutbox = null,
        RemoteEnergyTestPurchaseOutbox energyTestPurchaseOutbox = null,
        RemoteAppleIapOutbox appleIapOutbox = null)
    {
        this.remotePlayerDataStore = remotePlayerDataStore
            ?? throw new ArgumentNullException(nameof(remotePlayerDataStore));
        this.remoteEconomyDataStore = remoteEconomyDataStore
            ?? throw new ArgumentNullException(nameof(remoteEconomyDataStore));
        this.snapshotSaveOutbox = snapshotSaveOutbox ?? new RemoteSnapshotSaveOutbox();
        this.googlePlayIapOutbox = googlePlayIapOutbox;
        this.appleIapOutbox = appleIapOutbox;
        this.heroTestPurchaseOutbox = heroTestPurchaseOutbox;
        this.energyTestPurchaseOutbox = energyTestPurchaseOutbox;
        ownedPlayerDataStore = remotePlayerDataStore as IDisposable;
        ownedEconomyDataStore = ReferenceEquals(remotePlayerDataStore, remoteEconomyDataStore)
            ? null
            : remoteEconomyDataStore as IDisposable;
    }

    internal Task OpenGuestSessionAsync(ProjectSBackendSettings settings, CancellationToken token)
        => OpenGuestSessionForEnvironmentAsync(settings.Environment, settings.IdentityPoolId, token);

    // Environment and pool are captured together from the active backend settings.
    internal async Task OpenGuestSessionForEnvironmentAsync(string environment, string poolId, CancellationToken token)
    {
        if (remotePlayerDataStore is not IRemoteGuestSignInDataStore store
            || (environment != "dev" && environment != "live")) return;
        try
        {
            string guestSession = await store.SignInGuestAsync(token);
            if (!string.IsNullOrEmpty(guestSession))
                GuestLoginSession.SaveGuestToken(poolId, guestSession);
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
        var pendingSnapshots = snapshotSaveOutbox.LoadAll(playerId);
        var pendingPurchases = googlePlayIapOutbox?.LoadAll(playerId);
        var pendingApplePurchases = appleIapOutbox?.LoadAll(playerId);
        var pendingHero = heroTestPurchaseOutbox?.Load(playerId);
        var pendingEnergy = energyTestPurchaseOutbox?.Load(playerId);
        if (pendingHero?.request.expectedGemCost > 0 && remoteBootstrap.capabilities?.googlePlayTestHeroPriceCheck != true)
            throw new InvalidOperationException("Recovering this hero purchase requires server price checks.");
        if (pendingApplePurchases?.Count > 1
            || (appleIapOutbox?.HasUnsettled(playerId) == true
                && (googlePlayIapOutbox?.HasUnsettled(playerId) == true || pendingHero != null || pendingEnergy != null)))
            throw new InvalidOperationException("Multiple purchases need recovery before entry.");
        if (pendingSnapshots.Count > 0 && pendingApplePurchases != null)
            foreach (var purchase in pendingApplePurchases)
                if (purchase.prepared && !purchase.granted)
                    throw new InvalidOperationException("An Apple purchase and a later snapshot both need recovery.");
        // A final revision rejection can leave both journals when the app
        // exits while saving in-flight progress. Verify the permanent decision
        // again before replaying the saved runtime: a generic 409 or a success
        // must never authorize applying the snapshot over a purchase.
        if (pendingSnapshots.Count > 0 && pendingHero != null && pendingEnergy == null
            && googlePlayIapOutbox?.HasUnsettled(playerId) != true
            && remoteBootstrap.capabilities?.googlePlayTestHeroPurchase == true
            && remotePlayerDataStore is IRemoteHeroTestPurchaseDataStore heroRecovery)
        {
            try { await heroRecovery.PurchaseTestHeroAsync(pendingHero.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (error.StatusCode == 409
                && error.ErrorCode == "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")
            {
                heroTestPurchaseOutbox.Remove(playerId, pendingHero.request.requestId);
                pendingHero = null;
            }
        }
        if (pendingSnapshots.Count > 0 && pendingEnergy != null && pendingHero == null
            && googlePlayIapOutbox?.HasUnsettled(playerId) != true
            && remoteBootstrap.capabilities?.googlePlayTestEnergyPurchase == true
            && remotePlayerDataStore is IRemoteEnergyTestPurchaseDataStore energyRecovery)
        {
            try { await energyRecovery.PurchaseTestEnergyAsync(pendingEnergy.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (error.StatusCode == 409
                && error.ErrorCode == "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")
            {
                energyTestPurchaseOutbox.Remove(playerId, pendingEnergy.request.requestId);
                pendingEnergy = null;
            }
        }
        if (pendingEnergy != null && (pendingHero != null || pendingSnapshots.Count > 0 || googlePlayIapOutbox?.HasUnsettled(playerId) == true))
            throw new InvalidOperationException("Multiple purchases or saves need recovery before entry.");
        if (pendingHero != null && (pendingSnapshots.Count > 0 || googlePlayIapOutbox?.HasUnsettled(playerId) == true))
            throw new InvalidOperationException("Multiple purchases or saves need recovery before entry.");
        if (pendingSnapshots.Count > 0 && pendingPurchases != null)
            foreach (var purchase in pendingPurchases)
                if (purchase.prepared && !purchase.granted)
                    throw new InvalidOperationException("A purchase and a later snapshot both need recovery.");
        if (pendingSnapshots.Count > 0)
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

        if (pendingApplePurchases != null)
            foreach (var pendingApple in pendingApplePurchases)
            {
                var purchase = pendingApple;
                if (purchase.granted) continue;
                if (remoteBootstrap.capabilities?.appleIapSandbox != true
                    || remotePlayerDataStore is not IRemoteAppleIapDataStore purchaseStore)
                    throw new InvalidOperationException("The Apple Sandbox purchase cannot be recovered for this account.");
                bool finished = false;
                for (int attempt = 0; attempt < 3 && !finished; attempt++)
                {
                    var status = await purchaseStore.GetAppleIapStatusAsync(
                        new RemoteAppleIapStatusRequest { signedTransaction = purchase.signedTransaction }, cancellationToken);
                    if (status == null || status.productId != purchase.productId || status.gems != purchase.expectedGems)
                        throw new InvalidOperationException("The Apple Sandbox purchase status is invalid.");
                    if (status.granted)
                    {
                        var granted = status.snapshot;
                        if (granted?.wallet == null || granted.profileState?.playerId != playerId
                            || granted.snapshotVersion < economySnapshot.snapshotVersion
                            || (purchase.prepared && (granted.snapshotVersion < purchase.expectedSnapshotVersion
                                || granted.wallet.version < purchase.baselineWalletVersion
                                || (granted.snapshotVersion == purchase.expectedSnapshotVersion
                                    && (granted.wallet.version != purchase.baselineWalletVersion
                                        || granted.wallet.gold != purchase.baselineGold || granted.wallet.gem != purchase.baselineGem)))))
                            throw new InvalidOperationException("The Apple purchase snapshot is invalid.");
                        validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, granted);
                        if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                        if (!purchase.prepared) appleIapOutbox.Prepare(purchase, granted);
                        appleIapOutbox.MarkGranted(purchase);
                        economySnapshot = granted;
                        finished = true;
                        continue;
                    }
                    if (!purchase.prepared) appleIapOutbox.Prepare(purchase, economySnapshot);
                    else if (economySnapshot.snapshotVersion > purchase.expectedSnapshotVersion)
                        purchase = appleIapOutbox.ReprepareAfterNewerSnapshot(purchase, economySnapshot);
                    else if (economySnapshot.snapshotVersion < purchase.expectedSnapshotVersion)
                        throw new InvalidOperationException("The server snapshot is older than the pending Apple purchase.");
                    else if (economySnapshot.wallet == null || economySnapshot.wallet.version != purchase.baselineWalletVersion
                        || economySnapshot.wallet.gold != purchase.baselineGold || economySnapshot.wallet.gem != purchase.baselineGem)
                        throw new InvalidOperationException("The pending Apple purchase baseline does not match the server.");
                    RemoteAppleIapClaimResponse recovered;
                    try
                    {
                        recovered = await purchaseStore.ClaimAppleIapAsync(new RemoteAppleIapClaimRequest
                        { signedTransaction = purchase.signedTransaction, expectedSnapshotVersion = purchase.expectedSnapshotVersion },
                            cancellationToken);
                    }
                    catch (RemotePlayerApiException error) when (error.StatusCode == 409
                        && (error.ErrorCode == "SNAPSHOT_CONFLICT" || error.ErrorCode == "STATE_CONFLICT"))
                    {
                        var latest = await remoteEconomyDataStore.LoadEconomyAsync(cancellationToken);
                        validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, latest);
                        if (!validation.IsReady || latest?.profileState?.playerId != playerId
                            || latest.snapshotVersion < economySnapshot.snapshotVersion)
                            throw new InvalidOperationException("The Apple purchase recovery baseline is invalid.", error);
                        economySnapshot = latest;
                        continue;
                    }
                    var snapshot = recovered?.snapshot;
                    if (recovered == null || recovered.productId != purchase.productId || recovered.gems != purchase.expectedGems
                        || snapshot?.wallet == null || snapshot.profileState?.playerId != playerId
                        || snapshot.snapshotVersion < economySnapshot.snapshotVersion
                        || snapshot.wallet.version < purchase.baselineWalletVersion
                        || (!recovered.replayed && (snapshot.snapshotVersion != (long)purchase.expectedSnapshotVersion + 1
                            || snapshot.wallet.version != (long)purchase.baselineWalletVersion + 1
                            || snapshot.wallet.gem != (long)purchase.baselineGem + purchase.expectedGems
                            || snapshot.wallet.gold != purchase.baselineGold)))
                        throw new InvalidOperationException("The recovered Apple purchase response is invalid.");
                    validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, snapshot);
                    if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                    appleIapOutbox.MarkGranted(purchase);
                    economySnapshot = snapshot;
                    finished = true;
                }
                if (!finished) throw new InvalidOperationException("The Apple Sandbox purchase still needs recovery.");
            }

        if (pendingPurchases != null)
            foreach (PendingGooglePlayIap pendingPurchase in pendingPurchases)
            {
                var purchase = pendingPurchase;
                if (purchase.granted) continue;
                if (remoteBootstrap.capabilities?.googlePlayIapTest != true
                    || remotePlayerDataStore is not IRemoteGooglePlayIapDataStore purchaseStore)
                    throw new InvalidOperationException("The test purchase cannot be recovered for this account.");
                bool finished = false;
                for (int attempt = 0; attempt < 3 && !finished; attempt++)
                {
                    // The server receipt is the authority, including when a
                    // previous grant succeeded but its response was lost and
                    // Play later reports the purchase as cancelled/refunded.
                    var status = await purchaseStore.GetGooglePlayIapStatusAsync(
                        new RemoteGooglePlayIapStatusRequest { purchaseToken = purchase.purchaseToken }, cancellationToken);
                    if (status == null) throw new InvalidOperationException("The test purchase status is unavailable.");
                    if (status.granted)
                    {
                        if (!RemoteGooglePlayIapOutbox.MatchesReceipt(purchase, status.productId, status.gems))
                            throw new InvalidOperationException("The recorded purchase does not match the pending product.");
                        var granted = status.snapshot;
                        if (granted?.wallet == null || granted.profileState?.playerId != playerId
                            || granted.snapshotVersion < economySnapshot.snapshotVersion
                            || (purchase.prepared && (granted.snapshotVersion < purchase.expectedSnapshotVersion
                                || granted.wallet.version < purchase.baselineWalletVersion
                                || (granted.snapshotVersion == purchase.expectedSnapshotVersion
                                    && (granted.wallet.version != purchase.baselineWalletVersion
                                        || granted.wallet.gold != purchase.baselineGold || granted.wallet.gem != purchase.baselineGem)))))
                            throw new InvalidOperationException("The recorded purchase snapshot is invalid.");
                        validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, granted);
                        if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                        if (!purchase.prepared) googlePlayIapOutbox.Prepare(purchase, granted);
                        googlePlayIapOutbox.MarkGranted(purchase);
                        economySnapshot = granted;
                        finished = true;
                        continue;
                    }
                    if (!purchase.prepared) googlePlayIapOutbox.Prepare(purchase, economySnapshot);
                    else if (economySnapshot.snapshotVersion > purchase.expectedSnapshotVersion)
                        purchase = googlePlayIapOutbox.ReprepareAfterNewerSnapshot(purchase, economySnapshot);
                    else if (economySnapshot.snapshotVersion < purchase.expectedSnapshotVersion)
                        throw new InvalidOperationException("The server snapshot is older than the pending purchase.");

                    RemoteGooglePlayIapClaimResponse recovered;
                    try
                    {
                        recovered = await purchaseStore.ClaimGooglePlayIapAsync(new RemoteGooglePlayIapClaimRequest
                        {
                            purchaseToken = purchase.purchaseToken,
                            expectedSnapshotVersion = purchase.expectedSnapshotVersion
                        }, cancellationToken);
                    }
                    catch (RemotePlayerApiException error) when (error.StatusCode == 409 && error.ErrorCode == "PURCHASE_FINAL_CANCELLED")
                    {
                        // Only the server's atomically fenced final decision
                        // permits deleting a not-yet-granted purchase journal.
                        googlePlayIapOutbox.RemoveFinalCancelled(playerId, purchase.purchaseToken);
                        finished = true;
                        continue;
                    }
                    catch (RemotePlayerApiException error) when (error.StatusCode == 409
                        && (error.ErrorCode == "SNAPSHOT_CONFLICT" || error.ErrorCode == "PURCHASE_ALREADY_GRANTED"))
                    {
                        var latest = await remoteEconomyDataStore.LoadEconomyAsync(cancellationToken);
                        validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, latest);
                        if (!validation.IsReady || latest?.profileState?.playerId != playerId
                            || latest.snapshotVersion < economySnapshot.snapshotVersion
                            || (error.ErrorCode == "SNAPSHOT_CONFLICT"
                                && latest.snapshotVersion <= purchase.expectedSnapshotVersion))
                            throw new InvalidOperationException("The purchase recovery baseline is not safely newer.", error);
                        economySnapshot = latest;
                        continue;
                    }
                    var snapshot = recovered?.snapshot;
                    if (recovered == null || !RemoteGooglePlayIapOutbox.MatchesReceipt(purchase, recovered.productId, recovered.gems)
                        || snapshot?.wallet == null || snapshot.profileState?.playerId != playerId
                        || snapshot.snapshotVersion < purchase.expectedSnapshotVersion
                        || (!recovered.replayed && (snapshot.snapshotVersion != (long)purchase.expectedSnapshotVersion + 1
                            || snapshot.wallet.version != (long)purchase.baselineWalletVersion + 1
                            || snapshot.wallet.gem != (long)purchase.baselineGem + RemoteGooglePlayIapOutbox.ExpectedGems(purchase)
                            || snapshot.wallet.gold != purchase.baselineGold)))
                        throw new InvalidOperationException("The recovered purchase response is invalid.");
                    validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, snapshot);
                    if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                    googlePlayIapOutbox.MarkGranted(purchase);
                    economySnapshot = snapshot;
                    finished = true;
                }
                if (!finished) throw new InvalidOperationException("The test purchase still needs recovery.");
            }

        if (pendingHero != null)
        {
            if (remoteBootstrap.capabilities?.googlePlayTestHeroPurchase != true
                || remotePlayerDataStore is not IRemoteHeroTestPurchaseDataStore purchaseStore)
                throw new InvalidOperationException("The test hero purchase cannot be recovered for this account.");
            RemoteHeroTestPurchaseResponse recovered;
            try { recovered = await purchaseStore.PurchaseTestHeroAsync(pendingHero.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (RemoteSnapshotSaveService.IsFinalHeroTestRejection(error))
            {
                if (error.ErrorCode != "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")
                {
                    heroTestPurchaseOutbox.Remove(playerId, pendingHero.request.requestId);
                    throw new InvalidOperationException("The test hero purchase was rejected; restart to refresh the account.", error);
                }
                var fresh = await remoteEconomyDataStore.LoadEconomyAsync(cancellationToken);
                validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, fresh);
                if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                economySnapshot = fresh;
                remoteBootstrap.state = fresh.profileState;
                heroTestPurchaseOutbox.Remove(playerId, pendingHero.request.requestId);
                recovered = null;
            }
            if (recovered != null)
            {
                RemoteSnapshotSaveService.ValidateHeroTestResponse(playerId, pendingHero, recovered, null, startup: true);
                validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, recovered.snapshot);
                if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                economySnapshot = recovered.snapshot;
                heroTestPurchaseOutbox.Remove(playerId, pendingHero.request.requestId);
            }
        }

        if (pendingEnergy != null)
        {
            if (remoteBootstrap.capabilities?.googlePlayTestEnergyPurchase != true
                || remotePlayerDataStore is not IRemoteEnergyTestPurchaseDataStore purchaseStore)
                throw new InvalidOperationException("The test energy purchase cannot be recovered for this account.");
            RemoteEnergyTestPurchaseResponse recovered;
            try { recovered = await purchaseStore.PurchaseTestEnergyAsync(pendingEnergy.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (RemoteSnapshotSaveService.IsFinalEnergyTestRejection(error))
            {
                if (error.ErrorCode != "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")
                {
                    energyTestPurchaseOutbox.Remove(playerId, pendingEnergy.request.requestId);
                    throw new InvalidOperationException("The test energy purchase was rejected; restart to refresh the account.", error);
                }
                var fresh = await remoteEconomyDataStore.LoadEconomyAsync(cancellationToken);
                validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, fresh);
                if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                economySnapshot = fresh;
                remoteBootstrap.state = fresh.profileState;
                energyTestPurchaseOutbox.Remove(playerId, pendingEnergy.request.requestId);
                recovered = null;
            }
            if (recovered != null)
            {
                RemoteSnapshotSaveService.ValidateEnergyTestResponse(playerId, pendingEnergy, recovered, null, startup: true);
                validation = RemoteBootstrapServerStateValidator.Validate(remoteBootstrap, recovered.snapshot);
                if (!validation.IsReady) throw new InvalidOperationException(validation.FailureReason);
                economySnapshot = recovered.snapshot;
                energyTestPurchaseOutbox.Remove(playerId, pendingEnergy.request.requestId);
            }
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
