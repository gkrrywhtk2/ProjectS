using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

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
    readonly RemoteGooglePlayIapOutbox googlePlayOutbox;
    readonly RemoteAppleIapOutbox appleIapOutbox;
    readonly RemoteHeroTestPurchaseOutbox heroTestOutbox;
    readonly RemoteEnergyTestPurchaseOutbox energyTestOutbox;
    readonly Action<string, int> projectRefundAdjustment;
    readonly Action<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> snapshotConfirmed;
    static readonly HashSet<string> googlePlayProjectionNeedsRestart = new(StringComparer.Ordinal);
    static readonly HashSet<string> appleProjectionNeedsRestart = new(StringComparer.Ordinal);
    // If anything fails after runtime projection starts, never apply the same
    // adjustment again in this process. Bootstrap will project the server state.
    static readonly HashSet<string> refundProjectionNeedsRestart = new(StringComparer.Ordinal);
    static readonly HashSet<string> heroProjectionNeedsRestart = new(StringComparer.Ordinal);
    static readonly HashSet<string> energyProjectionNeedsRestart = new(StringComparer.Ordinal);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetGooglePlayProjectionState()
    {
        googlePlayProjectionNeedsRestart.Clear();
        appleProjectionNeedsRestart.Clear();
        refundProjectionNeedsRestart.Clear();
        heroProjectionNeedsRestart.Clear();
        energyProjectionNeedsRestart.Clear();
    }

    public RemoteSnapshotSaveService(
        IRemotePlayerSnapshotDataStore store,
        RemoteSnapshotSaveOutbox outbox,
        Func<RemoteEconomySnapshotResponse, CancellationToken, Task> projectGrantedSnapshot = null,
        RemoteGooglePlayIapOutbox googlePlayOutbox = null,
        Action<string, int> projectRefundAdjustment = null,
        RemoteHeroTestPurchaseOutbox heroTestOutbox = null,
        RemoteEnergyTestPurchaseOutbox energyTestOutbox = null,
        Action<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> snapshotConfirmed = null,
        RemoteAppleIapOutbox appleIapOutbox = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        this.projectGrantedSnapshot = projectGrantedSnapshot;
        this.googlePlayOutbox = googlePlayOutbox;
        this.appleIapOutbox = appleIapOutbox;
        this.projectRefundAdjustment = projectRefundAdjustment;
        this.heroTestOutbox = heroTestOutbox;
        this.energyTestOutbox = energyTestOutbox;
        this.snapshotConfirmed = snapshotConfirmed;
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
        bool devProgression = false,
        Func<bool> sessionStillMatches = null,
        Action beforeCapture = null,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse, bool> replayCoversChanges = null)
    {
        if (readBaseline == null) throw new ArgumentNullException(nameof(readBaseline));
        if (captureRuntime == null) throw new ArgumentNullException(nameof(captureRuntime));
        if (adoptAcknowledgement == null) throw new ArgumentNullException(nameof(adoptAcknowledgement));

        await gate.WaitAsync(cancellationToken);
        try
        {
            if (googlePlayOutbox?.HasUnsettled(playerId) == true)
                throw new InvalidOperationException("A test purchase must be recovered before saving again.");
            if (appleIapOutbox?.HasUnsettled(playerId) == true || appleProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("An Apple Sandbox purchase must be recovered before saving again.");
            if (heroTestOutbox?.Load(playerId) != null || heroProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("A test hero purchase must be recovered before saving again.");
            if (energyTestOutbox?.Load(playerId) != null || energyProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("A test energy purchase must be recovered before saving again.");
            return await SaveWithinGateAsync(playerId, trigger, readBaseline, captureRuntime,
                adoptAcknowledgement, cancellationToken, mailIds, devProgression, sessionStillMatches, beforeCapture,
                replayCoversChanges);
        }
        finally { gate.Release(); }
    }

    async Task<RemotePlayerSnapshotSaveResponse> SaveWithinGateAsync(
        string playerId, RemotePlayerSnapshotSaveTrigger trigger,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement,
        CancellationToken cancellationToken, string[] mailIds, bool devProgression,
        Func<bool> sessionStillMatches = null,
        Action beforeCapture = null,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse, bool> replayCoversChanges = null)
    {
            void RequireOriginalSession()
            {
                if (sessionStillMatches != null && !sessionStillMatches())
                    throw new InvalidOperationException("The snapshot account has changed; recover the pending save in its original session.");
            }
            async Task<RemotePlayerSnapshotSaveResponse> SendForOriginalSession(RemotePlayerSnapshotSaveRequest request)
            {
                try
                {
                    var response = await SendAndValidateAsync(playerId, request, cancellationToken, sessionStillMatches);
                    RequireOriginalSession();
                    return response;
                }
                catch
                {
                    // A progression-conflict response can contain a full
                    // snapshot too. Do not let its caller project it after a
                    // session change, and keep the old account's outbox.
                    RequireOriginalSession();
                    throw;
                }
            }
            RequireOriginalSession();
            IReadOnlyList<PendingRemoteSnapshotSave> pending = outbox.LoadAll(playerId);
            if (refundProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("Restart to recover a refund adjustment safely.");
            RemoteEconomySnapshotResponse latest = readBaseline();
            if (latest == null)
                throw new InvalidOperationException("The backend bootstrap snapshot is unavailable.");
            bool recoveredGrant = false;
            for (int index = 0; index < pending.Count; index++)
            {
                PendingRemoteSnapshotSave entry = pending[index];
                RemotePlayerSnapshotSaveResponse replay = await SendForOriginalSession(entry.Request);
                RequireExclusiveRevision(replay, entry.Request);
                BeginRefundProjection(playerId, replay, entry.Request, latest);
                adoptAcknowledgement(replay.snapshot);
                // A retried lobby save can satisfy this flush without advancing
                // the revision again. Grants and other side effects still require
                // their normal projection and capture sequence.
                if (replayCoversChanges != null && pending.Count == 1
                    && trigger == RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured
                    && entry.Request.trigger == nameof(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured)
                    && !IsServerGrant(entry.Request) && !devProgression && !(mailIds?.Length > 0)
                    && beforeCapture == null && replay.refundGemAdjustment == 0
                    && replayCoversChanges(entry.Request.snapshot, replay.snapshot))
                {
                    snapshotConfirmed?.Invoke(entry.Request.snapshot, replay.snapshot);
                    outbox.Remove(playerId, entry.RequestId);
                    return replay;
                }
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
                        RequireOriginalSession();
                        outbox.Remove(playerId, entry.RequestId);
                        return replay;
                    }
                }
                latest = replay.snapshot;

                if (index < pending.Count - 1)
                {
                    outbox.Remove(playerId, entry.RequestId);
                    CompleteRefundProjection(playerId, replay);
                }
                // Keep the final acknowledged envelope until the next one is
                // durably written. A crash between the two leaves a safe replay.
            }

            if (recoveredGrant)
            {
                await ProjectGrantedSnapshotAsync(latest, cancellationToken);
                RequireOriginalSession();
            }

            RequireOriginalSession();
            beforeCapture?.Invoke();
            RemoteEconomySnapshotResponse capturedSnapshot = captureRuntime(latest);
            RemotePlayerSnapshotSaveRequest current = new()
            {
                requestId = Guid.NewGuid().ToString("N"),
                trigger = trigger.ToString(),
                expectedSnapshotVersion = latest.snapshotVersion,
                snapshot = capturedSnapshot,
                mailIds = mailIds == null ? null : (string[])mailIds.Clone(),
                devProgression = devProgression,
                purchasedGemApplied = capturedSnapshot?.wallet?.purchasedGemApplied ?? 0,
                allowRefundRebase = projectRefundAdjustment != null
                    && SupportsRefundRebase(trigger.ToString())
                    && !devProgression && (mailIds == null || mailIds.Length == 0)
            };
            current = outbox.Enqueue(playerId, current).Request;
            if (pending.Count > 0)
            {
                outbox.Remove(playerId, pending[pending.Count - 1].RequestId);
                // At most the final pending adjustment can still be guarded;
                // the next durable request now carries the projected balance.
                refundProjectionNeedsRestart.Remove(playerId);
            }

            RemotePlayerSnapshotSaveResponse saved = await SendForOriginalSession(current);
            RequireExclusiveRevision(saved, current);
            BeginRefundProjection(playerId, saved, current, latest);
            adoptAcknowledgement(saved.snapshot);
            // The outbox freezes the actual request before the network wait;
            // the caller's captured object may have changed in the meantime.
            snapshotConfirmed?.Invoke(current.snapshot, saved.snapshot);
            if (IsServerGrant(current))
            {
                await ProjectGrantedSnapshotAsync(saved.snapshot, cancellationToken);
                RequireOriginalSession();
            }
            outbox.Remove(playerId, current.requestId);
            CompleteRefundProjection(playerId, saved);
            return saved;
    }

    /// <summary>
    /// Serializes the development-only purchase with snapshot saves. Runtime
    /// changes after the pre-save are preserved by the caller's wallet patch.
    /// An uncertain claim blocks future full snapshots until it is recovered.
    /// </summary>
    public async Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayTestAsync(
        string playerId, string purchaseToken, IRemoteGooglePlayIapDataStore purchaseStore,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement,
        Action<int> applyVerifiedGemDelta, Func<bool> sessionStillMatches,
        CancellationToken cancellationToken = default, bool devProgression = false,
        string productId = GooglePlayTestGemCatalog.Handful)
    {
        if (googlePlayOutbox == null || purchaseStore == null || readBaseline == null || captureRuntime == null
            || adoptAcknowledgement == null || applyVerifiedGemDelta == null || sessionStillMatches == null)
            throw new ArgumentNullException("Purchase recovery dependencies are required.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (heroTestOutbox?.Load(playerId) != null || heroProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("A test hero purchase must be recovered before purchasing again.");
            if (energyTestOutbox?.Load(playerId) != null || energyProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("A test energy purchase must be recovered before purchasing again.");
            if (appleIapOutbox?.HasUnsettled(playerId) == true || appleProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("An Apple Sandbox purchase must be recovered before purchasing again.");
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            PendingGooglePlayIap entry = googlePlayOutbox.GetOrCreate(playerId, purchaseToken, productId);
            if (entry.granted) return null; // Already projected or recovered during startup; only finish the store order.
            string operationKey = playerId + ":" + RemoteGooglePlayIapOutbox.AccountIdForPlayer(playerId);
            if (googlePlayProjectionNeedsRestart.Contains(operationKey))
                throw new InvalidOperationException("Restart to recover the committed purchase.");
            if (!entry.prepared)
            {
                // A store may redeliver a token granted on another installation.
                // Never upload stale local balances over that existing grant.
                var status = await purchaseStore.GetGooglePlayIapStatusAsync(
                    new RemoteGooglePlayIapStatusRequest { purchaseToken = purchaseToken }, cancellationToken);
                if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
                if (status == null || status.granted)
                    throw new InvalidOperationException("Restart to restore the purchase before saving.");
                var saved = await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                    readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, devProgression,
                    sessionStillMatches);
                if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
                googlePlayOutbox.Prepare(entry, saved.snapshot);
            }
            RemoteEconomySnapshotResponse baseline = readBaseline();
            if (baseline?.wallet == null || baseline.snapshotVersion != entry.expectedSnapshotVersion
                || baseline.wallet.version != entry.baselineWalletVersion
                || baseline.wallet.gold != entry.baselineGold || baseline.wallet.gem != entry.baselineGem)
                throw new InvalidOperationException("The purchase baseline changed; restart to recover it safely.");
            RemoteGooglePlayIapClaimResponse response;
            try
            {
                response = await purchaseStore.ClaimGooglePlayIapAsync(new RemoteGooglePlayIapClaimRequest
                {
                    purchaseToken = purchaseToken,
                    expectedSnapshotVersion = entry.expectedSnapshotVersion
                }, cancellationToken);
            }
            catch (RemotePlayerApiException error) when (error.StatusCode == 409 && error.ErrorCode == "PURCHASE_FINAL_CANCELLED")
            {
                if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.", error);
                // Server atomically proved that no grant exists and fenced
                // any later grant for this token before issuing this code.
                googlePlayOutbox.RemoveFinalCancelled(playerId, purchaseToken);
                throw;
            }
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            RemoteEconomySnapshotResponse current = readBaseline();
            if (current?.wallet == null || current.snapshotVersion != entry.expectedSnapshotVersion
                || current.wallet.version != entry.baselineWalletVersion
                || current.wallet.gold != entry.baselineGold || current.wallet.gem != entry.baselineGem)
                throw new InvalidOperationException("The purchase baseline changed; restart to recover it safely.");
            var snapshot = response?.snapshot;
            if (response == null || !RemoteGooglePlayIapOutbox.MatchesReceipt(entry, response.productId, response.gems))
                throw new InvalidOperationException("The server receipt does not match the pending product.");
            bool alreadyInBaseline = response != null && response.replayed && snapshot?.wallet != null
                && snapshot.snapshotVersion == entry.expectedSnapshotVersion
                && snapshot.wallet.version == entry.baselineWalletVersion
                && snapshot.wallet.gold == entry.baselineGold && snapshot.wallet.gem == entry.baselineGem;
            if (!alreadyInBaseline && (snapshot?.wallet == null
                || snapshot.snapshotVersion != (long)entry.expectedSnapshotVersion + 1
                || snapshot.wallet.version != (long)entry.baselineWalletVersion + 1
                || snapshot.wallet.gold != entry.baselineGold
                || snapshot.wallet.gem != (long)entry.baselineGem + RemoteGooglePlayIapOutbox.ExpectedGems(entry)))
                throw new InvalidOperationException("The purchase response conflicts with the saved game state.");
            if (!string.Equals(snapshot.profileState?.playerId, playerId, StringComparison.Ordinal))
                throw new InvalidOperationException("The purchase response belongs to a different account.");

            // Once projection begins, a local failure must be resolved by a
            // fresh bootstrap; retrying in the same process could add twice.
            googlePlayProjectionNeedsRestart.Add(operationKey);
            adoptAcknowledgement(snapshot);
            if (!alreadyInBaseline) applyVerifiedGemDelta(snapshot.wallet.gem - entry.baselineGem);
            googlePlayOutbox.MarkGranted(entry);
            googlePlayProjectionNeedsRestart.Remove(operationKey);
            return response;
        }
        finally { gate.Release(); }
    }

    /// <summary>Serialize a signed DEV Apple consumable with full snapshot writes.</summary>
    public async Task<RemoteAppleIapClaimResponse> ClaimAppleSandboxAsync(
        string playerId, string signedTransaction, string productId, IRemoteAppleIapDataStore purchaseStore,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement, Action<int> applyVerifiedGemDelta,
        Func<bool> sessionStillMatches, CancellationToken cancellationToken = default, bool devProgression = false)
    {
        if (appleIapOutbox == null || purchaseStore == null || readBaseline == null || captureRuntime == null
            || adoptAcknowledgement == null || applyVerifiedGemDelta == null || sessionStillMatches == null)
            throw new ArgumentNullException("Apple purchase recovery dependencies are required.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (googlePlayOutbox?.HasUnsettled(playerId) == true
                || heroTestOutbox?.Load(playerId) != null || energyTestOutbox?.Load(playerId) != null
                || heroProjectionNeedsRestart.Contains(playerId) || energyProjectionNeedsRestart.Contains(playerId)
                || appleProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("Another purchase must be recovered first.");
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            var entry = appleIapOutbox.GetOrCreate(playerId, signedTransaction, productId);
            if (entry.granted) return null;
            if (!entry.prepared)
            {
                var status = await purchaseStore.GetAppleIapStatusAsync(
                    new RemoteAppleIapStatusRequest { signedTransaction = signedTransaction }, cancellationToken);
                if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
                if (status == null || status.productId != productId || status.gems != entry.expectedGems || status.granted)
                    throw new InvalidOperationException("Restart to restore the Apple purchase before saving.");
                var saved = await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                    readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, devProgression,
                    sessionStillMatches);
                if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
                appleIapOutbox.Prepare(entry, saved.snapshot);
            }
            RemoteEconomySnapshotResponse baseline = readBaseline();
            RequireAppleBaseline(entry, baseline);
            var response = await purchaseStore.ClaimAppleIapAsync(new RemoteAppleIapClaimRequest
            { signedTransaction = signedTransaction, expectedSnapshotVersion = entry.expectedSnapshotVersion }, cancellationToken);
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            RequireAppleBaseline(entry, readBaseline());
            var snapshot = response?.snapshot;
            if (response == null || response.productId != entry.productId || response.gems != entry.expectedGems
                || snapshot?.wallet == null || snapshot.profileState?.playerId != playerId)
                throw new InvalidOperationException("The Apple purchase receipt is invalid.");
            bool alreadyInBaseline = response.replayed && snapshot.snapshotVersion == entry.expectedSnapshotVersion
                && snapshot.wallet.version == entry.baselineWalletVersion && snapshot.wallet.gold == entry.baselineGold
                && snapshot.wallet.gem == entry.baselineGem;
            if (!alreadyInBaseline && (snapshot.snapshotVersion != (long)entry.expectedSnapshotVersion + 1
                || snapshot.wallet.version != (long)entry.baselineWalletVersion + 1
                || snapshot.wallet.gold != entry.baselineGold
                || snapshot.wallet.gem != (long)entry.baselineGem + entry.expectedGems))
                throw new InvalidOperationException("The Apple purchase response conflicts with the saved state.");
            appleProjectionNeedsRestart.Add(playerId);
            adoptAcknowledgement(snapshot);
            if (!alreadyInBaseline) applyVerifiedGemDelta(entry.expectedGems);
            appleIapOutbox.MarkGranted(entry);
            appleProjectionNeedsRestart.Remove(playerId);
            return response;
        }
        finally { gate.Release(); }
    }

    static void RequireAppleBaseline(PendingAppleIap entry, RemoteEconomySnapshotResponse baseline)
    {
        if (baseline?.wallet == null || baseline.snapshotVersion != entry.expectedSnapshotVersion
            || baseline.wallet.version != entry.baselineWalletVersion || baseline.wallet.gold != entry.baselineGold
            || baseline.wallet.gem != entry.baselineGem)
            throw new InvalidOperationException("The Apple purchase baseline changed; restart to recover safely.");
    }

    public async Task<RemoteHeroTestPurchaseResponse> PurchaseTestHeroAsync(
        string playerId, string heroId, int expectedGemCost, IRemoteHeroTestPurchaseDataStore purchaseStore,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement,
        Action<RemoteEconomySnapshotResponse> projectVerifiedPurchase,
        Func<bool> sessionStillMatches, CancellationToken cancellationToken = default)
    {
        if (heroTestOutbox == null || purchaseStore == null || readBaseline == null || captureRuntime == null
            || adoptAcknowledgement == null || projectVerifiedPurchase == null || sessionStillMatches == null)
            throw new ArgumentNullException("Test hero purchase dependencies are required.");
        if (string.IsNullOrWhiteSpace(heroId) || expectedGemCost <= 0)
            throw new InvalidOperationException("A hero ID and positive hero price are required.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            if (googlePlayOutbox?.HasUnsettled(playerId) == true || heroTestOutbox.Load(playerId) != null
                || heroProjectionNeedsRestart.Contains(playerId) || energyTestOutbox?.Load(playerId) != null
                || energyProjectionNeedsRestart.Contains(playerId) || appleIapOutbox?.HasUnsettled(playerId) == true
                || appleProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("An earlier purchase must be recovered first.");
            var saved = await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, false, sessionStillMatches);
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            // The coordinator holds the acknowledged snapshot by reference;
            // freeze its version vector before awaiting another server call.
            var baseline = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(saved.snapshot));
            if (baseline?.wallet == null || baseline.heroes?.heroes == null
                || string.IsNullOrWhiteSpace(baseline.heroes.contentVersion)
                || !string.Equals(baseline.profileState?.playerId, playerId, StringComparison.Ordinal))
                throw new InvalidOperationException("The test hero purchase baseline is incomplete.");
            RemoteHeroProgress hero = Array.Find(baseline.heroes.heroes, item => item?.heroId == heroId);
            if (hero == null || hero.isOwned) throw new InvalidOperationException("The test hero is not eligible for purchase.");
            if (baseline.wallet.gem < expectedGemCost) throw new InvalidOperationException("The test hero purchase has insufficient gems.");
            var request = new RemoteHeroTestPurchaseRequest
            {
                requestId = Guid.NewGuid().ToString("N"), heroId = heroId, expectedGemCost = expectedGemCost,
                contentVersion = baseline.heroes.contentVersion,
                expectedSnapshotVersion = baseline.snapshotVersion,
                expectedWalletVersion = baseline.wallet.version, expectedHeroVersion = baseline.heroes.version
            };
            var entry = heroTestOutbox.Save(playerId, request, baseline.wallet);
            RemoteHeroTestPurchaseResponse response;
            try { response = await purchaseStore.PurchaseTestHeroAsync(entry.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (IsFinalHeroTestRejection(error))
            {
                // Only the server's durable, atomic final decision proves a
                // concurrent duplicate cannot later commit this request.
                if (error.ErrorCode == "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")
                {
                    // Persist changes made while the command was in flight before
                    // discarding its journal. Refund rebasing only applies when
                    // the server proves the intervening changes are refunds.
                    await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                        readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, false, sessionStillMatches);
                }
                heroTestOutbox.Remove(playerId, entry.request.requestId);
                throw;
            }
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            if (!SameBaselineRevisions(baseline, readBaseline()))
                throw new InvalidOperationException("The account state changed during the test hero purchase.");
            ValidateHeroTestResponse(playerId, entry, response, baseline, startup: false);
            heroProjectionNeedsRestart.Add(playerId);
            projectVerifiedPurchase(response.snapshot);
            adoptAcknowledgement(response.snapshot);
            heroTestOutbox.Remove(playerId, entry.request.requestId);
            heroProjectionNeedsRestart.Remove(playerId);
            return response;
        }
        finally { gate.Release(); }
    }

    internal static void ValidateHeroTestResponse(string playerId, PendingRemoteHeroTestPurchase entry,
        RemoteHeroTestPurchaseResponse response, RemoteEconomySnapshotResponse baseline, bool startup)
    {
        var request = entry?.request;
        var snapshot = response?.snapshot;
        if (request == null || response == null || response.requestId != request.requestId
            || response.command != "PurchaseHeroTest" || response.gemCost <= 0
            || response.gemCost != RemoteHeroTestPurchaseOutbox.ExpectedCost(entry)
            || !(response.heroId == request.heroId
                || (entry.schemaVersion < 3 && string.IsNullOrEmpty(response.heroId) && request.heroId == "hero_cozic"))
            || response.committedSnapshotVersion != (long)request.expectedSnapshotVersion + 1
            || snapshot?.wallet == null || snapshot.heroes?.heroes == null
            || !string.Equals(snapshot.profileState?.playerId, playerId, StringComparison.Ordinal)
            || snapshot.snapshotVersion < response.committedSnapshotVersion
            || (!response.replayed && snapshot.snapshotVersion != response.committedSnapshotVersion))
            throw new InvalidOperationException("The test hero purchase response is invalid.");
        if (startup && response.replayed && snapshot.snapshotVersion > response.committedSnapshotVersion) return;
        var hero = Array.Find(snapshot.heroes.heroes, item => item?.heroId == request.heroId);
        if (snapshot.snapshotVersion != response.committedSnapshotVersion || hero == null || !hero.isOwned
            || snapshot.wallet.version != (long)request.expectedWalletVersion + 1
            || snapshot.heroes.version != (long)request.expectedHeroVersion + 1
            || snapshot.wallet.gem != (long)entry.baselineGem - response.gemCost
            || snapshot.wallet.gold != entry.baselineGold)
            throw new InvalidOperationException("The test hero purchase response changed unexpectedly.");
        if (!startup && (baseline == null || baseline.snapshotVersion != request.expectedSnapshotVersion
            || snapshot.profileState.version != baseline.profileState?.version
            || snapshot.resources?.version != baseline.resources?.version
            || snapshot.skills?.version != baseline.skills?.version
            || snapshot.stages?.version != baseline.stages?.version
            || snapshot.box?.version != baseline.box?.version
            || snapshot.runes?.version != baseline.runes?.version))
            throw new InvalidOperationException("Another server change occurred during the test hero purchase.");
    }

    public async Task<RemoteEnergyTestPurchaseResponse> PurchaseTestEnergyAsync(
        string playerId, IRemoteEnergyTestPurchaseDataStore purchaseStore,
        Func<RemoteEconomySnapshotResponse> readBaseline,
        Func<RemoteEconomySnapshotResponse, RemoteEconomySnapshotResponse> captureRuntime,
        Action<RemoteEconomySnapshotResponse> adoptAcknowledgement,
        Action<RemoteEnergyTestPurchaseResponse, PendingRemoteEnergyTestPurchase> projectVerifiedPurchase,
        Func<bool> sessionStillMatches, CancellationToken cancellationToken = default)
    {
        if (energyTestOutbox == null || purchaseStore == null || readBaseline == null || captureRuntime == null
            || adoptAcknowledgement == null || projectVerifiedPurchase == null || sessionStillMatches == null)
            throw new ArgumentNullException("Test energy purchase dependencies are required.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            if (googlePlayOutbox?.HasUnsettled(playerId) == true || heroTestOutbox?.Load(playerId) != null
                || heroProjectionNeedsRestart.Contains(playerId) || energyTestOutbox.Load(playerId) != null
                || energyProjectionNeedsRestart.Contains(playerId) || appleIapOutbox?.HasUnsettled(playerId) == true
                || appleProjectionNeedsRestart.Contains(playerId))
                throw new InvalidOperationException("An earlier purchase must be recovered first.");
            var saved = await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, false, sessionStillMatches);
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            var baseline = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(saved.snapshot));
            if (baseline?.wallet == null || baseline.resources == null
                || !string.Equals(baseline.profileState?.playerId, playerId, StringComparison.Ordinal))
                throw new InvalidOperationException("The test energy purchase baseline is incomplete.");
            if (baseline.wallet.gem < 100) throw new InvalidOperationException("The test energy purchase has insufficient gems.");
            var request = new RemoteEnergyTestPurchaseRequest
            {
                requestId = Guid.NewGuid().ToString("N"), expectedSnapshotVersion = baseline.snapshotVersion,
                expectedWalletVersion = baseline.wallet.version, expectedResourceVersion = baseline.resources.version
            };
            var entry = energyTestOutbox.Save(playerId, request, baseline.wallet, baseline.resources);
            RemoteEnergyTestPurchaseResponse response;
            try { response = await purchaseStore.PurchaseTestEnergyAsync(entry.request, cancellationToken); }
            catch (RemotePlayerApiException error) when (IsFinalEnergyTestRejection(error))
            {
                if (error.ErrorCode == "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")
                {
                    // The saved envelope survives a crash even if the purchase
                    // journal has not yet been removed.
                    await SaveWithinGateAsync(playerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                        readBaseline, captureRuntime, adoptAcknowledgement, cancellationToken, null, false, sessionStillMatches);
                }
                energyTestOutbox.Remove(playerId, entry.request.requestId);
                throw;
            }
            if (!sessionStillMatches()) throw new InvalidOperationException("The purchase account has changed.");
            if (!SameBaselineRevisions(baseline, readBaseline()))
                throw new InvalidOperationException("The account state changed during the test energy purchase.");
            ValidateEnergyTestResponse(playerId, entry, response, baseline, startup: false);
            energyProjectionNeedsRestart.Add(playerId);
            projectVerifiedPurchase(response, entry);
            adoptAcknowledgement(response.snapshot);
            energyTestOutbox.Remove(playerId, entry.request.requestId);
            energyProjectionNeedsRestart.Remove(playerId);
            return response;
        }
        finally { gate.Release(); }
    }

    internal static void ValidateEnergyTestResponse(string playerId, PendingRemoteEnergyTestPurchase entry,
        RemoteEnergyTestPurchaseResponse response, RemoteEconomySnapshotResponse baseline, bool startup)
    {
        var request = entry?.request;
        var snapshot = response?.snapshot;
        if (request == null || response == null || response.requestId != request.requestId
            || response.command != "PurchaseEnergyTest" || response.gemCost != 100 || response.energyGranted != 20
            || !DateTime.TryParseExact(response.energyPurchaseDayKey, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _)
            || response.energyPurchasesToday < 1 || response.energyPurchasesToday > 5
            || response.committedSnapshotVersion != (long)request.expectedSnapshotVersion + 1
            || snapshot?.wallet == null || snapshot.resources == null
            || !string.Equals(snapshot.profileState?.playerId, playerId, StringComparison.Ordinal)
            || snapshot.snapshotVersion < response.committedSnapshotVersion
            || (!response.replayed && snapshot.snapshotVersion != response.committedSnapshotVersion))
            throw new InvalidOperationException("The test energy purchase response is invalid.");
        if (startup && response.replayed && snapshot.snapshotVersion > response.committedSnapshotVersion) return;
        int dayComparison = string.CompareOrdinal(response.energyPurchaseDayKey, entry.baselinePurchaseDayKey);
        int expectedCount = dayComparison == 0 ? entry.baselinePurchasesToday + 1 : 1;
        if (snapshot.snapshotVersion != response.committedSnapshotVersion || dayComparison < 0
            || response.energyPurchasesToday != expectedCount
            || snapshot.wallet.version != (long)request.expectedWalletVersion + 1
            || snapshot.resources.version != (long)request.expectedResourceVersion + 1
            || snapshot.wallet.gem != (long)entry.baselineGem - response.gemCost
            || snapshot.wallet.gold != entry.baselineGold
            || snapshot.resources.energy < (long)entry.baselineEnergy + response.energyGranted
            || snapshot.resources.energyPurchaseDayKey != response.energyPurchaseDayKey
            || snapshot.resources.energyPurchasesToday != response.energyPurchasesToday)
            throw new InvalidOperationException("The test energy purchase response changed unexpectedly.");
        if (!startup && (baseline == null || baseline.snapshotVersion != request.expectedSnapshotVersion
            // A server-side natural recovery requires a fresh bootstrap. It
            // cannot safely be distinguished from in-flight runtime recovery.
            || snapshot.resources.energy != (long)entry.baselineEnergy + response.energyGranted
            || snapshot.profileState.version != baseline.profileState?.version
            || snapshot.heroes?.version != baseline.heroes?.version
            || snapshot.skills?.version != baseline.skills?.version
            || snapshot.stages?.version != baseline.stages?.version
            || snapshot.box?.version != baseline.box?.version
            || snapshot.runes?.version != baseline.runes?.version))
            throw new InvalidOperationException("Another server change occurred during the test energy purchase.");
    }

    internal static bool IsFinalEnergyTestRejection(RemotePlayerApiException error) => error?.StatusCode == 409
        && (error.ErrorCode == "TEST_ENERGY_FINAL_INSUFFICIENT_CURRENCY"
            || error.ErrorCode == "TEST_ENERGY_FINAL_DAILY_LIMIT"
            || error.ErrorCode == "TEST_ENERGY_FINAL_STORAGE_LIMIT"
            || error.ErrorCode == "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT");

    static bool SameBaselineRevisions(RemoteEconomySnapshotResponse baseline, RemoteEconomySnapshotResponse current) =>
        baseline != null && current != null && baseline.snapshotVersion == current.snapshotVersion
        && baseline.profileState?.playerId == current.profileState?.playerId
        && baseline.profileState?.version == current.profileState?.version
        && baseline.wallet?.version == current.wallet?.version
        && baseline.resources?.version == current.resources?.version
        && baseline.heroes?.version == current.heroes?.version
        && baseline.skills?.version == current.skills?.version
        && baseline.stages?.version == current.stages?.version
        && baseline.box?.version == current.box?.version
        && baseline.runes?.version == current.runes?.version
        // Some read-model fields have no independent revision. Refuse to
        // replace the baseline if any of them changed while awaiting a reply.
        && string.Equals(JsonUtility.ToJson(baseline), JsonUtility.ToJson(current), StringComparison.Ordinal);

    internal static bool IsFinalHeroTestRejection(RemotePlayerApiException error) => error?.StatusCode == 409
        && (error.ErrorCode == "TEST_HERO_FINAL_INSUFFICIENT_CURRENCY"
            || error.ErrorCode == "TEST_HERO_FINAL_ALREADY_OWNED"
            || error.ErrorCode == "TEST_HERO_FINAL_PRICE_MISMATCH"
            || error.ErrorCode == "TEST_HERO_FINAL_STATE_REVISION_CONFLICT");

    async Task<RemotePlayerSnapshotSaveResponse> SendAndValidateAsync(
        string playerId,
        RemotePlayerSnapshotSaveRequest request,
        CancellationToken cancellationToken,
        Func<bool> sessionStillMatches = null)
    {
        RemotePlayerSnapshotSaveResponse response;
        try { response = await store.SaveAllAsync(request, cancellationToken); }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409
            && (string.Equals(error.ErrorCode, "PROGRESSION_REVISION_CONFLICT", StringComparison.Ordinal)
                || string.Equals(error.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal)))
        {
            if (sessionStillMatches != null && !sessionStillMatches())
                throw new InvalidOperationException("The snapshot account changed during conflict recovery.", error);
            // A refund-aware request that cannot be safely rebased must stay
            // durable. The conflict may also include unrelated changes; an
            // authoritative full projection would discard its local progress.
            if (request.allowRefundRebase && string.Equals(error.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal))
                throw;
            if (store is not IRemotePlayerProgressionDataStore progressionStore) throw;
            RemotePlayerProgressionResponse recovered = await progressionStore.LoadPlayerProgressionAsync(cancellationToken);
            if (sessionStillMatches != null && !sessionStillMatches())
                throw new InvalidOperationException("The snapshot account changed during conflict recovery.", error);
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
        if (response.refundGemAdjustment != 0)
        {
            if (response.refundGemAdjustment > 0 || !request.allowRefundRebase || request.devProgression || IsMailClaim(request)
                || !SupportsRefundRebase(request.trigger)
                || response.committedSnapshotVersion <= (long)request.expectedSnapshotVersion + 1
                || response.snapshotVersion != response.committedSnapshotVersion
                || !string.Equals(request.snapshot?.profileState?.playerId, playerId, StringComparison.Ordinal)
                || !string.Equals(response.snapshot.profileState?.playerId, playerId, StringComparison.Ordinal)
                || request.snapshot?.wallet == null || response.snapshot.wallet == null
                || (long)request.snapshot.wallet.gem + response.refundGemAdjustment != response.snapshot.wallet.gem)
                throw new InvalidOperationException("The refund adjustment acknowledgement is invalid.");
        }
        if (IsMailClaim(request)) ValidateMailAcknowledgement(response, request);
        if (request.trigger == nameof(RemotePlayerSnapshotSaveTrigger.RewardedAd)
            && (!response.replayed || response.snapshotVersion == (response.refundGemAdjustment != 0
                ? response.committedSnapshotVersion : request.expectedSnapshotVersion + 1)))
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
                // lastClaimedAt is a soft cooldown hint: servers or replayed responses that predate it may omit it.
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
    static bool SupportsRefundRebase(string trigger) =>
        trigger == nameof(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured)
        || trigger == nameof(RemotePlayerSnapshotSaveTrigger.ItemPurchased)
        || trigger == nameof(RemotePlayerSnapshotSaveTrigger.RewardedAd)
        || trigger == nameof(RemotePlayerSnapshotSaveTrigger.StageEnded);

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
        long expected = IsMailClaim(request) || response.refundGemAdjustment != 0
            ? response.committedSnapshotVersion : (long)request.expectedSnapshotVersion + 1;
        if (response.snapshotVersion != expected)
            throw new InvalidOperationException(
                "The server snapshot advanced after this save. Restart to restore the latest server state.");
    }

    void BeginRefundProjection(string playerId, RemotePlayerSnapshotSaveResponse response,
        RemotePlayerSnapshotSaveRequest request, RemoteEconomySnapshotResponse baseline)
    {
        if (response.refundGemAdjustment == 0) return;
        if (projectRefundAdjustment == null || baseline?.snapshotVersion != request.expectedSnapshotVersion
            || refundProjectionNeedsRestart.Contains(playerId))
            throw new InvalidOperationException("Restart to recover the refund adjustment safely.");
        refundProjectionNeedsRestart.Add(playerId);
        projectRefundAdjustment(playerId, response.refundGemAdjustment);
    }

    static void CompleteRefundProjection(string playerId, RemotePlayerSnapshotSaveResponse response)
    {
        if (response.refundGemAdjustment != 0) refundProjectionNeedsRestart.Remove(playerId);
    }
}
