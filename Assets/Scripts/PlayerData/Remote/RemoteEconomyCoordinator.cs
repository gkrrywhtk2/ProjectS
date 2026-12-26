using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Unity-facing bridge for the staged economy ownership rollout. It delegates
/// projects backend snapshots into gameplay managers. Connected gameplay
/// mutations stay in runtime managers and a full snapshot is sent only at a
/// configured save event.
/// </summary>
public sealed class RemoteEconomyCoordinator : MonoBehaviour
{
    static RemoteEconomyCoordinator instance;

    ProjectSBackendSettings settings;
    RemoteEconomySyncService syncService;
    RemotePlayerDataStore snapshotStore;
    RemoteSnapshotSaveOutbox snapshotSaveOutbox;
    RemoteSnapshotSaveService snapshotSaveService;
    RemoteGooglePlayIapOutbox googlePlayIapOutbox;
    RemoteAppleIapOutbox appleIapOutbox;
    RemoteHeroTestPurchaseOutbox heroTestPurchaseOutbox;
    RemoteEnergyTestPurchaseOutbox energyTestPurchaseOutbox;
    RemoteLiveGooglePlayIapOutbox liveGooglePlayOutbox;
    RemoteLiveGooglePlayIapRecovery liveGooglePlayRecovery;
    bool testGemCommandActive;
    bool testGemCommandRecoveryPending;
    string pendingDailyLoginRequestId;
    int pendingDailyLoginSnapshotVersion;
    string pendingMailId;
    string pendingMailRequestId;
    int pendingMailSnapshotVersion;
    readonly SemaphoreSlim mailClaimGate = new(1, 1);
    Task<RemoteEconomySyncResult> initializationTask;
    Task foregroundSynchronizationTask;
    bool initialized;
    bool wasInBackground;
    bool loadoutDirty;
    bool loadoutConflict;
    int loadoutTransitionDepth;
    double loadoutSaveAt;
    Task<bool> loadoutSaveTask;
    readonly HashSet<(int stage, int level, int box)> pendingStageRewards = new();
    RemoteGuestBootstrapResult stageRewardSession;
    bool batchingStageRewards;
    object runeFusionSession;
    string[] runeFusionIngredients;
    OwnedRuneData pendingRuneFusionResult;
    bool runeFusionSaving;
    int pendingRuneFusionGoldCost;

    CurrencyManager currencyManager;
    HeroManager heroManager;
    HeroProgressManager heroProgressManager;
    RuneManager runeManager;
    UserProfileManager userProfileManager;
    SkillManager skillManager;
    SkillProgressManager skillProgressManager;
    StageProgressManager stageProgressManager;
    BoxProgressManager boxProgressManager;

    public static bool IsEnabledForCurrentBuild
    {
        get
        {
            // Connected sessions use runtime managers and the configured
            // full-snapshot boundary. Per-action /commands are a legacy path.
            if (IsDeferredSnapshotSaveEnabled)
            {
                return false;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild;
        }
    }

    public static bool IsDeferredSnapshotSaveEnabled => BackendSession.State == BackendSessionState.Ready
        && BackendSession.EconomySnapshot != null;

    public static bool IsHeroProgressEnabledForCurrentBuild
    {
        get
        {
            if (IsDeferredSnapshotSaveEnabled)
            {
                return false;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteHeroProgressOwnershipEnabledForCurrentBuild;
        }
    }

    public static bool IsSkillProgressEnabledForCurrentBuild
    {
        get
        {
            if (IsDeferredSnapshotSaveEnabled)
            {
                return false;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteSkillProgressOwnershipEnabledForCurrentBuild;
        }
    }

    public static bool IsStageProgressEnabledForCurrentBuild
    {
        get
        {
            if (IsDeferredSnapshotSaveEnabled)
            {
                return false;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteStageProgressOwnershipEnabledForCurrentBuild;
        }
    }

    public static bool IsBoxProgressEnabledForCurrentBuild
    {
        get
        {
            if (IsDeferredSnapshotSaveEnabled)
            {
                return false;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteBoxProgressOwnershipEnabledForCurrentBuild;
        }
    }

    public bool IsApplyingSnapshot { get; private set; }

    public RemoteStageRun ActiveStageRun => syncService?.CurrentSnapshot?.activeStageRun;
    public RemoteEconomySnapshotResponse CurrentSnapshot => syncService?.CurrentSnapshot;
    public bool TestGemCommandBlocksCheckout => testGemCommandActive || testGemCommandRecoveryPending;
    public static RemoteEconomyCoordinator Existing => instance;
    internal bool HasPendingStageRewards => pendingStageRewards.Count > 0
        && ReferenceEquals(stageRewardSession, BackendSession.HandshakeResult);
    public bool HasPendingDevProgression => userProfileManager != null && userProfileManager.HasPendingDevProgression;
    public bool HasUnacknowledgedSnapshot => HasPendingSnapshotSave();
    public bool HasPendingRuneFusion => runeFusionIngredients != null
        && ReferenceEquals(runeFusionSession, BackendSession.HandshakeResult);
    public int PendingRuneFusionGoldCost => HasPendingRuneFusion ? pendingRuneFusionGoldCost : 0;

    public async Task<int[]> LoadRuneFusionCostsAsync(CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled) throw new InvalidOperationException("Rune fusion requires a connected session.");
        var session = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var snapshot = await snapshotStore.LoadEconomyAsync(cancellationToken);
        if (!IsSameSnapshotSession(session, playerId))
            throw new InvalidOperationException("The account changed while loading rune fusion costs.");
        if (snapshot?.balance == null)
            throw new InvalidOperationException("The server did not provide rune fusion costs.");
        return snapshot.balance.runeFusionGold;
    }

    public bool BeginRuneFusion(string targetId, string ingredient1, string ingredient2, int goldCost)
    {
        if (!IsDeferredSnapshotSaveEnabled || HasPendingRuneFusion
            || string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(ingredient1)
            || string.IsNullOrWhiteSpace(ingredient2) || goldCost < 0 || goldCost > 100_000_000) return false;
        runeFusionSession = BackendSession.HandshakeResult;
        runeFusionIngredients = new[] { targetId, ingredient1, ingredient2 };
        pendingRuneFusionResult = null;
        pendingRuneFusionGoldCost = goldCost;
        return true;
    }

    public async Task<OwnedRuneData> SavePendingRuneFusionAsync()
    {
        if (!IsDeferredSnapshotSaveEnabled || !HasPendingRuneFusion || runeFusionSaving)
            return null;
        runeFusionSaving = true;
        var session = runeFusionSession;
        try
        {
            var response = await SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                beforeCapture: () =>
                {
                    if (!HasPendingRuneFusion || !ReferenceEquals(session, runeFusionSession))
                        throw new InvalidOperationException("The rune fusion account changed before saving.");
                    if (pendingRuneFusionResult == null)
                    {
                        if (!runeManager.TryFuseRunesWithGold(runeFusionIngredients[0], runeFusionIngredients[1],
                            runeFusionIngredients[2], currencyManager, pendingRuneFusionGoldCost, out pendingRuneFusionResult))
                            throw new InvalidOperationException("The runes or gold for fusion are no longer available.");
                    }
                    if (!HasRuneFusionResult(runeManager.GetInventoryOwnedRunesSnapshot(), pendingRuneFusionResult, runeFusionIngredients))
                        throw new InvalidOperationException("The pending rune fusion no longer matches the runtime inventory.");
                });
            if (!HasPendingRuneFusion || !ReferenceEquals(session, runeFusionSession))
                throw new InvalidOperationException("The rune fusion account changed before acknowledgement.");
            if (!HasRuneFusionResult(response?.snapshot?.runeInstances, pendingRuneFusionResult, runeFusionIngredients))
                throw new InvalidOperationException("The server did not acknowledge the rune fusion.");
            if (!HasRuneFusionResult(runeManager.GetInventoryOwnedRunesSnapshot(), pendingRuneFusionResult, runeFusionIngredients))
                throw new InvalidOperationException("The confirmed rune fusion is missing from the runtime inventory.");
            OwnedRuneData result = pendingRuneFusionResult;
            runeFusionIngredients = null;
            pendingRuneFusionResult = null;
            runeFusionSession = null;
            return result;
        }
        catch (RemoteSnapshotProgressionConflictException)
        {
            // SaveAllAtTriggerAsync has already restored the authoritative snapshot;
            // this request was definitively rejected rather than left uncertain.
            if (ReferenceEquals(session, runeFusionSession))
            {
                runeFusionIngredients = null;
                pendingRuneFusionResult = null;
                runeFusionSession = null;
            }
            throw;
        }
        finally
        {
            if (pendingRuneFusionResult == null && ReferenceEquals(session, runeFusionSession))
            {
                runeFusionIngredients = null;
                runeFusionSession = null;
            }
            runeFusionSaving = false;
        }
    }

    static bool HasRuneFusionResult(IReadOnlyList<OwnedRuneData> runes, OwnedRuneData result, string[] ingredients)
    {
        if (runes == null || result?.runeData == null || ingredients == null) return false;
        bool found = false;
        foreach (var rune in runes)
        {
            if (rune == null) continue;
            if (Array.IndexOf(ingredients, rune.ownedRuneId) >= 0) return false;
            if (rune.ownedRuneId == result.ownedRuneId && rune.runeData == result.runeData) found = true;
        }
        return found;
    }

    static bool HasRuneFusionResult(RemoteRuneInstance[] runes, OwnedRuneData result, string[] ingredients)
    {
        if (runes == null || result?.runeData == null || ingredients == null) return false;
        bool found = false;
        foreach (var rune in runes)
        {
            if (rune == null) continue;
            if (Array.IndexOf(ingredients, rune.ownedRuneId) >= 0) return false;
            if (rune.ownedRuneId == result.ownedRuneId && rune.runeDefinitionId == result.runeData.RuneId
                && rune.location == RemoteRuneLocation.Inventory) found = true;
        }
        return found;
    }

    public Task FlushPendingDevProgressionAsync(CancellationToken token = default) => HasPendingDevProgression
        ? SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, token) : Task.CompletedTask;

    public async Task ApplyProgressionSnapshotAsync(RemoteEconomySnapshotResponse snapshot,
        CancellationToken cancellationToken = default, bool preservePendingBoxUpgrade = false)
    {
        if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
        if (HasPendingStageRewards && !ConfirmsStageRewards(snapshot))
            throw new InvalidOperationException("Battle progress is missing pending stage rewards.");
        CacheReferences();
        EnsureRequiredManagers();
        // Battle progression responses contain the last saved economy. An
        // upgrade made since then must survive both start and settlement.
        BoxProgressData pendingBox = null;
        int? pendingGold = null;
        var baseline = CurrentSnapshot ?? BackendSession.EconomySnapshot;
        if (preservePendingBoxUpgrade && IsDeferredSnapshotSaveEnabled
            && baseline?.box != null && boxProgressManager != null)
        {
            var runtimeBox = boxProgressManager.GetRuntimeDataCopy();
            if (runtimeBox.level != baseline.box.level)
            {
                if (snapshot.box == null || snapshot.wallet == null || baseline.wallet == null
                    || snapshot.box.level != baseline.box.level)
                    throw new InvalidOperationException("Cannot safely merge the pending box upgrade with the server snapshot.");

                long gold = (long)snapshot.wallet.gold + currencyManager.Gold - baseline.wallet.gold;
                if (gold < 0 || gold > int.MaxValue)
                    throw new InvalidOperationException("Cannot safely merge the pending box upgrade cost with the server wallet.");

                // Stage clears can unlock skins on the server while the local
                // level is pending. Retain both sets of unlocks.
                foreach (var skin in snapshot.box.skins ?? Array.Empty<RemoteBoxSkinProgress>())
                {
                    if (skin == null || !skin.isUnlocked || string.IsNullOrWhiteSpace(skin.skinId)) continue;
                    var existing = runtimeBox.skins.Find(item => item != null && item.skinId == skin.skinId);
                    if (existing != null) existing.isUnlocked = true;
                    else runtimeBox.skins.Add(new BoxSkinProgressData { skinId = skin.skinId, isUnlocked = true });
                }
                if (runtimeBox.selectedSkinId == baseline.box.selectedSkinId)
                    runtimeBox.selectedSkinId = snapshot.box.selectedSkinId;
                pendingBox = runtimeBox;
                pendingGold = (int)gold;
            }
        }
        settings ??= ProjectSBackendSettings.LoadFromResources();
        syncService ??= new RemoteEconomySyncService(settings);
        syncService.AdoptServerBootstrapSnapshot(snapshot);
        await ApplySnapshotAndPersistAsync(snapshot, cancellationToken, pendingBox != null);
        if (pendingBox != null)
        {
            boxProgressManager.SetRuntimeData(pendingBox, true);
            currencyManager.SetGold(pendingGold.Value);
        }
        initialized = true;
    }

    public async Task<RemoteDailyLoginState> LoadDailyLoginStateAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException("Daily login requires a ready backend session.");
        }

        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        RemoteEconomySnapshotResponse snapshot = await snapshotStore.LoadEconomyAsync(cancellationToken);
        return snapshot.dailyLogin;
    }

    public async Task<RemoteDailyLoginClaimResponse> ClaimDailyLoginAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException("Daily login requires a ready backend session.");
        }

        if (pendingDailyLoginRequestId == null)
        {
            // Flush local runtime changes before projecting the server grant.
            // The claim then advances the snapshot revision in its own transaction.
            RemotePlayerSnapshotSaveResponse saved = await SaveAllAtTriggerAsync(
                RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, cancellationToken);
            pendingDailyLoginSnapshotVersion = saved.snapshotVersion;
            pendingDailyLoginRequestId = Guid.NewGuid().ToString("N");
        }

        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        RemoteDailyLoginClaimResponse response;
        try
        {
            response = await snapshotStore.ClaimDailyLoginAsync(
                pendingDailyLoginSnapshotVersion, pendingDailyLoginRequestId, cancellationToken);
        }
        catch (RemotePlayerApiException exception) when (
            string.Equals(exception.ErrorCode, "DAILY_LOGIN_ALREADY_CLAIMED", StringComparison.Ordinal)
            || string.Equals(exception.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal))
        {
            pendingDailyLoginRequestId = null;
            throw;
        }
        if (response?.snapshot == null || response.claimedDay < 1 || response.claimedDay > 7)
        {
            throw new InvalidOperationException("The daily login claim response is incomplete.");
        }

        syncService ??= new RemoteEconomySyncService(settings);
        syncService.AdoptServerBootstrapSnapshot(response.snapshot);
        await ApplySnapshotAndPersistAsync(response.snapshot, cancellationToken);
        pendingDailyLoginRequestId = null;
        initialized = true;
        return response;
    }

    /// <summary>
    /// Records only a claimed daily-quest reward count. Quest progress and
    /// completion state remain in the local daily-quest store.
    /// </summary>
    public async Task<RemoteDailyQuestClaimCountResponse> RecordDailyQuestClaimCountAsync(
        string requestId,
        CancellationToken cancellationToken = default)
    {
        if (BackendSession.State != BackendSessionState.Ready)
        {
            throw new InvalidOperationException("Daily quest claim counts require a ready backend session.");
        }

        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured)
        {
            throw new InvalidOperationException("Configured ProjectS backend settings are required.");
        }

        snapshotStore ??= new RemotePlayerDataStore(settings);
        return await snapshotStore.RecordDailyQuestClaimCountAsync(requestId, cancellationToken);
    }

    public async Task<RemoteMailListResponse> LoadMailAsync(CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException("Mailbox requires a ready backend session.");
        }
        if (pendingMailRequestId != null)
        {
            // A previous HTTP response or local projection may have failed
            // after the server committed the grant. Settle that receipt first.
            await ClaimMailAsync(pendingMailId, cancellationToken);
        }
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        foreach (PendingRemoteSnapshotSave pending in snapshotSaveOutbox.LoadAll(GetSnapshotPlayerId()))
            if (pending.Request.mailIds?.Length > 0)
            {
                await ClaimAllMailAsync(pending.Request.mailIds, cancellationToken);
                break;
            }
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        return await snapshotStore.LoadMailAsync(cancellationToken);
    }

    public async Task<RemoteMailClaimResponse> ClaimMailAsync(
        string mailId, CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException("Mailbox requires a ready backend session.");
        }
        await mailClaimGate.WaitAsync(cancellationToken);
        try
        {
            if (pendingMailRequestId != null && !string.Equals(pendingMailId, mailId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Retry the pending mail claim before claiming another mail.");
            }
            if (pendingMailRequestId == null)
            {
                RemotePlayerSnapshotSaveResponse saved = await SaveAllAtTriggerAsync(
                    RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, cancellationToken);
                pendingMailSnapshotVersion = saved.snapshotVersion;
                pendingMailId = mailId;
                pendingMailRequestId = Guid.NewGuid().ToString("N");
            }
            settings ??= ProjectSBackendSettings.LoadFromResources();
            snapshotStore ??= new RemotePlayerDataStore(settings);
            RemoteMailClaimResponse response;
            try
            {
                response = await snapshotStore.ClaimMailAsync(
                    mailId, pendingMailSnapshotVersion, pendingMailRequestId, cancellationToken);
            }
            catch (RemotePlayerApiException exception) when (
                string.Equals(exception.ErrorCode, "STATE_REVISION_CONFLICT", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_EXPIRED", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_CANCELLED", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_NOT_FOUND", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_REWARD_FULL", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "INVENTORY_FULL", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "RUNE_STATE_REQUIRED", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_ITEM_UNSUPPORTED", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "MAIL_REWARD_INVALID", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "REWARD_OVERFLOW", StringComparison.Ordinal)
                || string.Equals(exception.ErrorCode, "SNAPSHOT_TOO_LARGE", StringComparison.Ordinal))
            {
                pendingMailId = null;
                pendingMailRequestId = null;
                throw;
            }
            if (response?.snapshot == null)
            {
                throw new InvalidOperationException("The mail claim response is incomplete.");
            }
            syncService ??= new RemoteEconomySyncService(settings);
            syncService.AdoptServerBootstrapSnapshot(response.snapshot);
            await ApplySnapshotAndPersistAsync(response.snapshot, cancellationToken);
            pendingMailId = null;
            pendingMailRequestId = null;
            initialized = true;
            return response;
        }
        finally
        {
            mailClaimGate.Release();
        }
    }

    public async Task<RemoteMailDismissResponse> DismissClaimedMailAsync(
        string[] mailIds, CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException("Mailbox requires a ready backend session.");
        }
        await mailClaimGate.WaitAsync(cancellationToken);
        try
        {
            settings ??= ProjectSBackendSettings.LoadFromResources();
            snapshotStore ??= new RemotePlayerDataStore(settings);
            return await snapshotStore.DismissClaimedMailAsync(mailIds, cancellationToken);
        }
        finally
        {
            mailClaimGate.Release();
        }
    }

    public async Task<RemotePlayerSnapshotSaveResponse> ClaimAllMailAsync(
        string[] mailIds, CancellationToken cancellationToken = default)
    {
        if (mailIds == null || mailIds.Length == 0 || mailIds.Length > 100)
            throw new ArgumentException("Between 1 and 100 mail IDs are required.", nameof(mailIds));
        await mailClaimGate.WaitAsync(cancellationToken);
        try
        {
            if (pendingMailRequestId != null)
                throw new InvalidOperationException("Retry the pending individual mail claim first.");
            // Save the runtime and grant all selected mail in the same HTTP request.
            // The snapshot outbox retains the exact body until projection succeeds.
            return await SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
                cancellationToken, mailIds);
        }
        finally { mailClaimGate.Release(); }
    }

    internal bool CanClaimStageRewards()
    {
        if (IsApplyingSnapshot || loadoutConflict || loadoutTransitionDepth != 0
            || pendingMailRequestId != null || mailClaimGate.CurrentCount == 0
            || pendingDailyLoginRequestId != null || HasPendingDevProgression) return false;

        // Replaying a server grant projects a whole wallet and inventory before
        // capture. Ordinary pending uploads can safely be followed by new claims.
        if (!HasPendingStageRewards && snapshotSaveOutbox != null)
            foreach (var pending in snapshotSaveOutbox.LoadAll(GetSnapshotPlayerId()))
                if (pending.Request.devProgression || pending.Request.mailIds?.Length > 0) return false;
        return true;
    }

    // Reward dialogs can stay open longer than the loadout debounce. Keep the
    // batch open until the last available chest, menu exit or an explicit flush.
    internal void RequestStageRewardSave(StageLevelProgressData stage, int boxIndex)
    {
        if (!ReferenceEquals(stageRewardSession, BackendSession.HandshakeResult))
        {
            pendingStageRewards.Clear();
            stageRewardSession = BackendSession.HandshakeResult;
        }
        pendingStageRewards.Add((stage.stageNumber, stage.stageLevel, boxIndex));
        batchingStageRewards = stage.rewardBoxes.Exists(box => box != null && box.unlocked && !box.claimed);
        loadoutDirty = true;
        loadoutSaveAt = Time.realtimeSinceStartupAsDouble;
    }

    internal void EndStageRewardBatch()
    {
        if (!batchingStageRewards) return;
        batchingStageRewards = false;
        loadoutSaveAt = Time.realtimeSinceStartupAsDouble;
    }

    bool ConfirmsStageRewards(RemoteEconomySnapshotResponse snapshot)
    {
        if (snapshot?.stages?.stages == null) return false;
        foreach (var claim in pendingStageRewards)
        {
            var stage = Array.Find(snapshot.stages.stages, s => s != null
                && s.stageNumber == claim.stage && s.stageLevel == claim.level);
            if (stage?.rewardBoxes == null || !Array.Exists(stage.rewardBoxes,
                box => box != null && box.boxIndex == claim.box && box.claimed)) return false;
        }
        return true;
    }

    bool StageRewardReplayCoversChanges(RemoteEconomySnapshotResponse sent, RemoteEconomySnapshotResponse confirmed)
    {
        if (!HasPendingStageRewards || !ConfirmsStageRewards(confirmed) || sent?.resources == null) return false;
        // Compare against the frozen upload, using its original revisions.
        // Time passing while offline isn't another gameplay edit. A changed
        // energy balance, inventory or additional claim still needs a save.
        var current = CreateRuntimeSnapshot(sent);
        current.resources.serverNow = sent.resources.serverNow;
        current.resources.nextEnergyRecoveryAt = sent.resources.nextEnergyRecoveryAt;
        return JsonUtility.ToJson(current) == JsonUtility.ToJson(sent);
    }

    // Only explicit gameplay edits schedule this debounce; authoritative bootstrap
    // projections do not call TryRequestSave. All uploads still use the one snapshot gate.
    public void RequestLoadoutSave()
    {
        if (!IsDeferredSnapshotSaveEnabled || loadoutConflict) return;
        loadoutDirty = true;
        loadoutSaveAt = Time.realtimeSinceStartupAsDouble + 1;
    }

    void Update()
    {
        if (PlayerAccountReset.IsBlocking) return;
        if (loadoutDirty && !batchingStageRewards && loadoutSaveTask == null && !loadoutConflict && loadoutTransitionDepth == 0
            && IsDeferredSnapshotSaveEnabled && Time.realtimeSinceStartupAsDouble >= loadoutSaveAt
            && IsLoadoutMenuReady())
            _ = FlushLoadoutSaveAsync();
    }

    bool IsLoadoutMenuReady()
    {
        var gameState = FindFirstObjectByType<GameStateManager>();
        return (gameState == null || gameState.IsReady) && string.IsNullOrEmpty(ActiveStageRun?.runId);
    }

    public static IDisposable BeginLoadoutTransition()
    {
        if (!IsDeferredSnapshotSaveEnabled) return null;
        var owner = GetOrCreate();
        owner.loadoutTransitionDepth++;
        return new LoadoutTransition(owner);
    }

    sealed class LoadoutTransition : IDisposable
    {
        RemoteEconomyCoordinator owner;
        public LoadoutTransition(RemoteEconomyCoordinator value) => owner = value;
        public void Dispose()
        {
            if (owner != null) owner.loadoutTransitionDepth = Mathf.Max(0, owner.loadoutTransitionDepth - 1);
            owner = null;
        }
    }

    public Task<bool> FlushLoadoutSaveAsync()
    {
        EndStageRewardBatch();
        if (!IsDeferredSnapshotSaveEnabled || loadoutConflict) return Task.FromResult(!loadoutDirty);
        if (loadoutSaveTask != null) return loadoutSaveTask;
        if (!loadoutDirty || !IsLoadoutMenuReady()) return Task.FromResult(!loadoutDirty);
        loadoutSaveTask = SaveLoadoutAsync();
        return loadoutSaveTask;
    }

    async Task<bool> SaveLoadoutAsync()
    {
        await Task.Yield();
        try
        {
            using (PlayLoading.SuppressBackendRequestOverlay())
            {
                // A second edit made during the first save needs one more snapshot.
                // The menu transition stops new automatic saves while a run starts.
                for (int attempt = 0; attempt < 2 && loadoutDirty; attempt++)
                {
                    if (batchingStageRewards) break;
                    loadoutDirty = false;
                    if (!HasPendingStageRewards && !HasPendingSnapshotSave())
                    {
                        CacheReferences();
                        EnsureRequiredManagers();
                        var baseline = CurrentSnapshot ?? BackendSession.EconomySnapshot;
                        if (SelectedLoadoutSignature(CreateRuntimeSnapshot(baseline)) == SelectedLoadoutSignature(baseline))
                            break;
                    }
                    await SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
                    if (HasPendingStageRewards && !loadoutDirty)
                        throw new InvalidOperationException("The server did not confirm all claimed stage rewards.");
                }
            }
            return !loadoutDirty;
        }
        catch (Exception exception)
        {
            loadoutDirty = true;
            loadoutSaveAt = double.PositiveInfinity; // Retry at the next edit, explicit flush, or foreground sync.
            loadoutConflict = exception is RemotePlayerApiException api && api.ErrorCode == "STATE_REVISION_CONFLICT";
            if (HasPendingStageRewards) BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            Debug.LogWarning("[RemoteSnapshot] Lobby save pending: " + exception.Message, this);
            return false;
        }
        finally { loadoutSaveTask = null; }
    }

    public static string SelectedLoadoutSignature(RemoteEconomySnapshotResponse snapshot)
    {
        string heroId = snapshot?.heroes?.selectedHeroId ?? string.Empty;
        var hero = Array.Find(snapshot?.heroes?.heroes ?? Array.Empty<RemoteHeroProgress>(), item => item?.heroId == heroId);
        var equipment = Array.Find(snapshot?.runes?.equipment ?? Array.Empty<RemoteRuneEquipment>(), item => item?.heroId == heroId);
        var signature = new System.Text.StringBuilder(heroId).Append(':').Append(hero?.level ?? 0);
        for (int i = 0; i < RuneManager.MaxRuneSlotCount; i++)
        {
            string ownedId = equipment?.slots != null && i < equipment.slots.Length ? equipment.slots[i] : string.Empty;
            var rune = Array.Find(snapshot?.runeInstances ?? Array.Empty<RemoteRuneInstance>(), item => item?.ownedRuneId == ownedId);
            signature.Append('|').Append(ownedId).Append('=').Append(rune?.runeDefinitionId);
        }
        return signature.ToString();
    }

    public void RequestSaveAllAtTrigger(RemotePlayerSnapshotSaveTrigger trigger)
    {
        _ = SaveAllAtTriggerWithLoggingAsync(trigger);
    }

    public Task RequestSaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger trigger)
    {
        return SaveAllAtTriggerAsync(trigger);
    }

    async Task SaveAllAtTriggerWithLoggingAsync(RemotePlayerSnapshotSaveTrigger trigger)
    {
        try
        {
            await SaveAllAtTriggerAsync(trigger, CancellationToken.None);
        }
        catch (Exception exception)
        {
            BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            Debug.LogWarning(
                $"[RemoteSnapshot] Save at {trigger} failed; the runtime cache remains available for the next save event. " +
                exception.Message,
                this);
        }
    }

    public async Task<RemotePlayerSnapshotSaveResponse> SaveAllAtTriggerAsync(
        RemotePlayerSnapshotSaveTrigger trigger,
        CancellationToken cancellationToken = default,
        string[] mailIds = null,
        Action beforeCapture = null)
    {
        if (!IsDeferredSnapshotSaveEnabled)
        {
            throw new InvalidOperationException(
                "Full snapshot saving requires a ready backend session with its bootstrap snapshot.");
        }

        var requestedSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        if (!IsSameSnapshotSession(requestedSession, playerId))
            throw new InvalidOperationException("The snapshot account changed while initializing.");

        CacheReferences();
        EnsureRequiredManagers();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured)
            throw new InvalidOperationException("Configured backend settings are required for snapshot saving.");

        snapshotStore ??= new RemotePlayerDataStore(settings);
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        googlePlayIapOutbox ??= new RemoteGooglePlayIapOutbox();
        if (settings.Environment == "dev") appleIapOutbox ??= new RemoteAppleIapOutbox();
        if (settings.Environment == "dev") heroTestPurchaseOutbox ??= new RemoteHeroTestPurchaseOutbox();
        if (settings.Environment == "dev") energyTestPurchaseOutbox ??= new RemoteEnergyTestPurchaseOutbox();
        snapshotSaveService ??= new RemoteSnapshotSaveService(snapshotStore, snapshotSaveOutbox,
            ApplySnapshotAndPersistAsync, googlePlayIapOutbox, ApplyVerifiedRefundAdjustment, heroTestPurchaseOutbox, energyTestPurchaseOutbox,
            UserProfileManager.ConfirmSavedProfileIcons, appleIapOutbox);
        syncService ??= new RemoteEconomySyncService(settings);

        RemotePlayerSnapshotSaveResponse response;
        bool devProgression = userProfileManager.HasPendingDevProgression;
        if (devProgression) userProfileManager.BeginDevProgressionSave();
        try
        {
            response = await snapshotSaveService.SaveAsync(
                playerId, trigger, () => CurrentSnapshot ?? BackendSession.EconomySnapshot,
                CreateRuntimeSnapshot, snapshot => syncService.AdoptServerBootstrapSnapshot(snapshot), cancellationToken, mailIds, devProgression,
                () => IsSameSnapshotSession(requestedSession, playerId), beforeCapture,
                HasPendingStageRewards ? StageRewardReplayCoversChanges : null);
        }
        catch (RemoteSnapshotProgressionConflictException exception)
        {
            if (!IsSameSnapshotSession(requestedSession, playerId))
                throw new InvalidOperationException("The snapshot account changed before conflict recovery.", exception);
            // The server definitively rejected this revision. Never re-upload the
            // old account state on top of an administrative progression change.
            pendingStageRewards.Clear();
            batchingStageRewards = false;
            await ApplyProgressionSnapshotAsync(exception.Snapshot, cancellationToken);
            throw;
        }
        finally
        {
            if (devProgression && userProfileManager != null) userProfileManager.EndDevProgressionSave();
        }

        if (HasPendingStageRewards && ConfirmsStageRewards(response.snapshot))
        {
            pendingStageRewards.Clear();
            batchingStageRewards = false;
        }
        loadoutConflict = false;
        PlayerPublicProfileClient.NotifySaved();
        initialized = true;
        Debug.Log(
            $"[RemoteSnapshot] trigger={trigger}, version={response.snapshotVersion}, " +
            $"gold={response.snapshot.wallet?.gold}, replayed={response.replayed}.",
            this);
        return response;
    }

    public async Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayTestAsync(
        string purchaseToken, string productId, CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTest != true)
            throw new InvalidOperationException("Google Play test purchasing is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The purchase account changed while initializing.");
        CacheReferences();
        EnsureRequiredManagers();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || settings.Environment != "dev")
            throw new InvalidOperationException("Google Play test purchasing is restricted to development.");
        snapshotStore ??= new RemotePlayerDataStore(settings);
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        googlePlayIapOutbox ??= new RemoteGooglePlayIapOutbox();
        if (settings.Environment == "dev") appleIapOutbox ??= new RemoteAppleIapOutbox();
        if (settings.Environment == "dev") heroTestPurchaseOutbox ??= new RemoteHeroTestPurchaseOutbox();
        if (settings.Environment == "dev") energyTestPurchaseOutbox ??= new RemoteEnergyTestPurchaseOutbox();
        snapshotSaveService ??= new RemoteSnapshotSaveService(snapshotStore, snapshotSaveOutbox,
            ApplySnapshotAndPersistAsync, googlePlayIapOutbox, ApplyVerifiedRefundAdjustment, heroTestPurchaseOutbox, energyTestPurchaseOutbox,
            UserProfileManager.ConfirmSavedProfileIcons, appleIapOutbox);
        syncService ??= new RemoteEconomySyncService(settings);
        bool devProgression = userProfileManager.HasPendingDevProgression;
        if (devProgression) userProfileManager.BeginDevProgressionSave();
        try
        {
            var response = await snapshotSaveService.ClaimGooglePlayTestAsync(playerId, purchaseToken, snapshotStore,
                () => CurrentSnapshot ?? BackendSession.EconomySnapshot, CreateRuntimeSnapshot,
                snapshot => syncService.AdoptServerBootstrapSnapshot(snapshot),
                currencyManager.ApplyVerifiedGooglePlayTestGemDelta,
                () => IsSameSnapshotSession(purchaseSession, playerId),
                cancellationToken, devProgression, productId);
            initialized = true;
            return response;
        }
        finally
        {
            if (devProgression && userProfileManager != null) userProfileManager.EndDevProgressionSave();
        }
    }

    public async Task<RemoteLiveGooglePlayClaimResponse> ClaimGooglePlayLiveAsync(
        string purchaseToken, string productId = RemoteLiveGooglePlayIapOutbox.ProductId,
        CancellationToken cancellationToken = default)
    {
        if (!BackendSession.UsesGooglePlayLiveServerOwnedGem || BackendSession.LiveGemWallet == null)
            throw new InvalidOperationException("Live Google Play purchase recovery is unavailable.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || (settings.Environment != "live" && settings.Environment != "dev"))
            throw new InvalidOperationException("Google Play purchasing requires a configured server.");
        CacheReferences();
        if (currencyManager == null) throw new InvalidOperationException("The currency manager is unavailable.");
        snapshotStore ??= new RemotePlayerDataStore(settings);
        liveGooglePlayOutbox ??= new RemoteLiveGooglePlayIapOutbox();
        liveGooglePlayRecovery ??= new RemoteLiveGooglePlayIapRecovery(liveGooglePlayOutbox);
        var wallet = BackendSession.LiveGemWallet;
        return await liveGooglePlayRecovery.ClaimAsync(playerId, purchaseToken, snapshotStore, wallet,
            () => IsSameSnapshotSession(purchaseSession, playerId) && ReferenceEquals(BackendSession.LiveGemWallet, wallet),
            purchasedGemTotal =>
            {
                if (!IsSameSnapshotSession(purchaseSession, playerId) || currencyManager == null)
                    throw new InvalidOperationException("The purchase account changed before projection.");
                // The receipt carries the server's purchase-ledger total; the
                // runtime gem balance only absorbs the part it lacks.
                currencyManager.ApplyVerifiedLivePurchasedGemTotal(purchasedGemTotal);
            }, cancellationToken, productId);
    }

    public async Task<RemoteAppleIapClaimResponse> ClaimAppleSandboxAsync(string signedTransaction,
        string productId, CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox != true)
            throw new InvalidOperationException("Apple Sandbox purchasing is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The purchase account changed while initializing.");
        CacheReferences();
        EnsureRequiredManagers();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || settings.Environment != "dev")
            throw new InvalidOperationException("Apple Sandbox purchases are restricted to development.");
        snapshotStore ??= new RemotePlayerDataStore(settings);
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        googlePlayIapOutbox ??= new RemoteGooglePlayIapOutbox();
        appleIapOutbox ??= new RemoteAppleIapOutbox();
        heroTestPurchaseOutbox ??= new RemoteHeroTestPurchaseOutbox();
        energyTestPurchaseOutbox ??= new RemoteEnergyTestPurchaseOutbox();
        snapshotSaveService ??= new RemoteSnapshotSaveService(snapshotStore, snapshotSaveOutbox,
            ApplySnapshotAndPersistAsync, googlePlayIapOutbox, ApplyVerifiedRefundAdjustment, heroTestPurchaseOutbox,
            energyTestPurchaseOutbox, UserProfileManager.ConfirmSavedProfileIcons, appleIapOutbox);
        syncService ??= new RemoteEconomySyncService(settings);
        bool devProgression = userProfileManager.HasPendingDevProgression;
        if (devProgression) userProfileManager.BeginDevProgressionSave();
        try
        {
            var response = await snapshotSaveService.ClaimAppleSandboxAsync(playerId, signedTransaction, productId, snapshotStore,
                () => CurrentSnapshot ?? BackendSession.EconomySnapshot, CreateRuntimeSnapshot,
                snapshot => syncService.AdoptServerBootstrapSnapshot(snapshot),
                currencyManager.ApplyVerifiedGooglePlayTestGemDelta,
                () => IsSameSnapshotSession(purchaseSession, playerId), cancellationToken, devProgression);
            initialized = true;
            return response;
        }
        finally { if (devProgression && userProfileManager != null) userProfileManager.EndDevProgressionSave(); }
    }

    public async Task<RemoteAppleLedgerClaimResponse> ClaimAppleSandboxLedgerAsync(string signedTransaction,
        string productId, CancellationToken cancellationToken = default)
    {
        if (!BackendSession.UsesGooglePlayLiveServerOwnedGem || BackendSession.LiveGemWallet == null
            || !(BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true
                || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true)
            || !GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int expectedGems))
            throw new InvalidOperationException("The shared Apple purchase ledger is unavailable.");
        var session = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        var wallet = BackendSession.LiveGemWallet;
        CacheReferences();
        if (currencyManager == null) throw new InvalidOperationException("The currency manager is unavailable.");
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var result = await snapshotStore.ClaimAppleLedgerAsync(signedTransaction, cancellationToken);
        if (!IsSameSnapshotSession(session, playerId) || !ReferenceEquals(BackendSession.LiveGemWallet, wallet)
            || result == null || result.productId != productId || result.gems != expectedGems)
            throw new InvalidOperationException("The Apple purchase account or receipt changed.");
        wallet.Apply(playerId, result.gem, result.gemVersion, total =>
        {
            if (!IsSameSnapshotSession(session, playerId) || currencyManager == null)
                throw new InvalidOperationException("The Apple purchase account changed before projection.");
            currencyManager.ApplyVerifiedLivePurchasedGemTotal(total);
        });
        return result;
    }

    public async Task<RemoteAppleNoAdsResponse> GetAppleSandboxNoAdsAsync(CancellationToken cancellationToken = default)
    {
        if (!(BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true))
            throw new InvalidOperationException("Apple Sandbox entitlement is unavailable.");
        var session = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var result = await snapshotStore.GetAppleNoAdsAsync(cancellationToken);
        if (!IsSameSnapshotSession(session, playerId) || result == null
            || (result.owned && result.productId != GooglePlayNoAdsCatalog.ProductId))
            throw new InvalidOperationException("The Apple Sandbox entitlement response is invalid.");
        return result;
    }

    public async Task<RemoteAppleNoAdsResponse> ClaimAppleSandboxNoAdsAsync(string signedTransaction,
        CancellationToken cancellationToken = default)
    {
        if (!(BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true))
            throw new InvalidOperationException("Apple Sandbox entitlement is unavailable.");
        var session = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var result = await snapshotStore.ClaimAppleNoAdsAsync(signedTransaction, cancellationToken);
        if (!IsSameSnapshotSession(session, playerId) || result == null || !result.owned
            || result.productId != GooglePlayNoAdsCatalog.ProductId)
            throw new InvalidOperationException("The Apple Sandbox entitlement receipt is invalid.");
        return result;
    }

    public async Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetLiveGoogleNoAdsEntitlementAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsLiveNoAdsSession())
            throw new InvalidOperationException("Live ad-removal recovery is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var entitlement = await snapshotStore.GetLiveGoogleNoAdsEntitlementAsync(
            new RemoteLiveGoogleNoAdsStatusRequest { packageName = GoogleLiveBillingTestPolicy.ProductionPackage },
            cancellationToken);
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The account changed while checking ad-removal ownership.");
        if (entitlement == null || (entitlement.owned && entitlement.productId != GooglePlayNoAdsCatalog.ProductId))
            throw new InvalidOperationException("The ad-removal entitlement response is invalid.");
        return entitlement;
    }

    public async Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetDevGoogleNoAdsEntitlementAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsDevNoAdsSession())
            throw new InvalidOperationException("Development ad-removal recovery is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var entitlement = await snapshotStore.GetDevGoogleNoAdsEntitlementAsync(
            new RemoteLiveGoogleNoAdsStatusRequest { packageName = "com.ninedragonsgames.shootshoothero.dev" },
            cancellationToken);
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The account changed while checking development ad-removal ownership.");
        if (entitlement == null || (entitlement.owned && entitlement.productId != GooglePlayNoAdsCatalog.ProductId))
            throw new InvalidOperationException("The development ad-removal entitlement response is invalid.");
        return entitlement;
    }

    public async Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimLiveGoogleNoAdsAsync(string purchaseToken,
        bool restore, CancellationToken cancellationToken = default)
    {
        if (!IsLiveNoAdsSession())
            throw new InvalidOperationException("Live ad-removal recovery is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var receipt = await snapshotStore.ClaimLiveGoogleNoAdsAsync(new RemoteLiveGoogleNoAdsClaimRequest
        {
            purchaseToken = purchaseToken,
            packageName = GoogleLiveBillingTestPolicy.ProductionPackage,
            productType = "noAds",
            restore = restore
        }, cancellationToken);
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The account changed while restoring ad-removal ownership.");
        if (receipt == null || !receipt.granted || !receipt.owned
            || receipt.productId != GooglePlayNoAdsCatalog.ProductId)
            throw new InvalidOperationException("The ad-removal purchase receipt is invalid.");
        return receipt;
    }

    public async Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimDevGoogleNoAdsAsync(string purchaseToken,
        bool restore, CancellationToken cancellationToken = default)
    {
        if (!IsDevNoAdsSession())
            throw new InvalidOperationException("Development ad-removal recovery is unavailable for this session.");
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        snapshotStore ??= new RemotePlayerDataStore(settings);
        var receipt = await snapshotStore.ClaimDevGoogleNoAdsAsync(new RemoteLiveGoogleNoAdsClaimRequest
        {
            purchaseToken = purchaseToken,
            packageName = "com.ninedragonsgames.shootshoothero.dev",
            productType = "noAds",
            restore = restore
        }, cancellationToken);
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The account changed while restoring development ad-removal ownership.");
        if (receipt == null || !receipt.granted || !receipt.owned
            || receipt.productId != GooglePlayNoAdsCatalog.ProductId)
            throw new InvalidOperationException("The development ad-removal purchase receipt is invalid.");
        return receipt;
    }

    bool IsLiveNoAdsSession() => BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds == true
        && !string.IsNullOrWhiteSpace(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId)
        && ProjectSBackendSettings.LoadFromResources()?.Environment == "live";

    bool IsDevNoAdsSession() => BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds == true
        && !string.IsNullOrWhiteSpace(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId)
        && ProjectSBackendSettings.LoadFromResources()?.Environment == "dev";

    void ApplyVerifiedRefundAdjustment(string playerId, int adjustment)
    {
        if (BackendSession.State != BackendSessionState.Ready
            || !string.Equals(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, playerId, StringComparison.Ordinal)
            || currencyManager == null)
            throw new InvalidOperationException("The refund account changed before its runtime adjustment.");
        currencyManager.ApplyVerifiedRefundGemAdjustment(adjustment);
    }

    bool TryBeginTestGemCommand()
    {
        if (TestGemCommandBlocksCheckout || GuestLoginSession.IsChangingAccount || PlayerAccountReset.IsBlocking)
            return false;
        var play = GooglePlayTestPurchaseService.Existing;
        if (play?.BlocksAccountChanges == true) return false;
        if (Application.platform == RuntimePlatform.Android
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTest == true
            && (play == null || !play.ReadyForTestGameCommands)) return false;
        testGemCommandActive = true;
        return true;
    }

    void EndTestGemCommand(string playerId)
    {
        try
        {
            testGemCommandRecoveryPending = Guid.TryParse(playerId, out _)
                && (heroTestPurchaseOutbox?.Load(playerId) != null || energyTestPurchaseOutbox?.Load(playerId) != null);
        }
        catch
        {
            // A corrupt journal must block a second purchase until repaired.
            testGemCommandRecoveryPending = true;
        }
        finally { testGemCommandActive = false; }
    }

    public async Task<RemoteEconomyCommandResult> PurchaseTestHeroAsync(string heroId, CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled || !BackendSession.UsesGooglePlayTestServerOwnedGem
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayTestHeroPurchase != true
            || !GooglePlayTestHeroCatalog.TryGetCost(heroId, GooglePlayTestHeroCatalog.CurrentVersion, out _)
            || (heroId != "hero_cozic"
                && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayTestHeroPurchaseAllHeroes != true))
            return RemoteEconomyCommandResult.Failure("TEST_HERO_PURCHASE_UNAVAILABLE", null);
        if (!TryBeginTestGemCommand()) return RemoteEconomyCommandResult.Failure("TEST_HERO_PURCHASE_UNAVAILABLE", null);
        string owner = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        try { return await PurchaseTestHeroCoreAsync(heroId, cancellationToken); }
        finally { EndTestGemCommand(owner); }
    }

    async Task<RemoteEconomyCommandResult> PurchaseTestHeroCoreAsync(string heroId, CancellationToken cancellationToken)
    {
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The test hero purchase account changed while initializing.");
        CacheReferences();
        EnsureRequiredManagers();
        if (!GooglePlayTestHeroCatalog.TryGetCost(heroId, GooglePlayTestHeroCatalog.CurrentVersion, out int cost))
            return RemoteEconomyCommandResult.Failure("TEST_HERO_PURCHASE_UNAVAILABLE", null);
        var heroData = Array.Find(heroManager.HeroDataSO ?? Array.Empty<HeroData>(),
            item => item != null && item.HeroId == heroId);
        if (heroData == null || heroData.price != cost)
            return RemoteEconomyCommandResult.Failure("TEST_HERO_PURCHASE_UNAVAILABLE", null);
        if (currencyManager.Gem < cost)
            return RemoteEconomyCommandResult.Failure("INSUFFICIENT_CURRENCY", null);
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || settings.Environment != "dev" || userProfileManager.HasPendingDevProgression)
            return RemoteEconomyCommandResult.Failure("TEST_HERO_PURCHASE_UNAVAILABLE", null);
        snapshotStore ??= new RemotePlayerDataStore(settings);
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        googlePlayIapOutbox ??= new RemoteGooglePlayIapOutbox();
        appleIapOutbox ??= new RemoteAppleIapOutbox();
        heroTestPurchaseOutbox ??= new RemoteHeroTestPurchaseOutbox();
        energyTestPurchaseOutbox ??= new RemoteEnergyTestPurchaseOutbox();
        snapshotSaveService ??= new RemoteSnapshotSaveService(snapshotStore, snapshotSaveOutbox,
            ApplySnapshotAndPersistAsync, googlePlayIapOutbox, ApplyVerifiedRefundAdjustment, heroTestPurchaseOutbox, energyTestPurchaseOutbox,
            UserProfileManager.ConfirmSavedProfileIcons, appleIapOutbox);
        syncService ??= new RemoteEconomySyncService(settings);
        try
        {
            var response = await snapshotSaveService.PurchaseTestHeroAsync(playerId, heroId, snapshotStore,
                () => CurrentSnapshot ?? BackendSession.EconomySnapshot, CreateRuntimeSnapshot,
                snapshot => syncService.AdoptServerBootstrapSnapshot(snapshot), snapshot =>
                {
                    if (BackendSession.State != BackendSessionState.Ready
                        || !ReferenceEquals(BackendSession.HandshakeResult, purchaseSession)
                        || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId)
                        throw new InvalidOperationException("The test hero purchase account changed.");
                    var heroes = heroManager.HeroDataSO;
                    var progress = heroProgressManager.GetProgress(heroes, heroId);
                    if (progress == null || progress.isOwned || (long)currencyManager.Gem - cost != snapshot.wallet.gem)
                        throw new InvalidOperationException("The test hero purchase runtime changed.");
                    if (!heroProgressManager.TrySetOwned(heroes, heroId, true))
                        throw new InvalidOperationException("The test hero purchase could not be projected.");
                    currencyManager.ApplyVerifiedTestHeroPurchase(heroId, snapshot.wallet.gem);
                }, () => BackendSession.State == BackendSessionState.Ready
                    && ReferenceEquals(BackendSession.HandshakeResult, purchaseSession)
                    && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == playerId, cancellationToken);
            return RemoteEconomyCommandResult.Success(response.snapshot, response.replayed);
        }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409 && error.ErrorCode == "TEST_HERO_FINAL_INSUFFICIENT_CURRENCY")
        {
            return RemoteEconomyCommandResult.Failure(error.ErrorCode, null);
        }
    }

    public async Task<EnergyPurchaseResult> PurchaseTestEnergyAsync(int gemCost, int amount, int dailyLimit,
        CancellationToken cancellationToken = default)
    {
        if (!IsDeferredSnapshotSaveEnabled || !BackendSession.UsesGooglePlayTestServerOwnedGem
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayTestEnergyPurchase != true
            || gemCost != 100 || amount != 20 || dailyLimit != 5)
            return EnergyPurchaseResult.Unavailable;
        if (!TryBeginTestGemCommand()) return EnergyPurchaseResult.Unavailable;
        string owner = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        try { return await PurchaseTestEnergyCoreAsync(gemCost, cancellationToken); }
        finally { EndTestGemCommand(owner); }
    }

    async Task<EnergyPurchaseResult> PurchaseTestEnergyCoreAsync(int gemCost, CancellationToken cancellationToken)
    {
        var purchaseSession = BackendSession.HandshakeResult;
        string playerId = GetSnapshotPlayerId();
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        if (!IsSameSnapshotSession(purchaseSession, playerId))
            throw new InvalidOperationException("The test energy purchase account changed while initializing.");
        CacheReferences();
        EnsureRequiredManagers();
        if (currencyManager.Gem < gemCost)
        {
            currencyManager.NotifyInsufficientCurrency(CurrencyKind.Gem);
            return EnergyPurchaseResult.InsufficientGems;
        }
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || settings.Environment != "dev" || userProfileManager.HasPendingDevProgression)
            return EnergyPurchaseResult.Unavailable;
        snapshotStore ??= new RemotePlayerDataStore(settings);
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        googlePlayIapOutbox ??= new RemoteGooglePlayIapOutbox();
        appleIapOutbox ??= new RemoteAppleIapOutbox();
        heroTestPurchaseOutbox ??= new RemoteHeroTestPurchaseOutbox();
        energyTestPurchaseOutbox ??= new RemoteEnergyTestPurchaseOutbox();
        snapshotSaveService ??= new RemoteSnapshotSaveService(snapshotStore, snapshotSaveOutbox,
            ApplySnapshotAndPersistAsync, googlePlayIapOutbox, ApplyVerifiedRefundAdjustment, heroTestPurchaseOutbox, energyTestPurchaseOutbox,
            UserProfileManager.ConfirmSavedProfileIcons, appleIapOutbox);
        syncService ??= new RemoteEconomySyncService(settings);
        try
        {
            await snapshotSaveService.PurchaseTestEnergyAsync(playerId, snapshotStore,
                () => CurrentSnapshot ?? BackendSession.EconomySnapshot, CreateRuntimeSnapshot,
                snapshot => syncService.AdoptServerBootstrapSnapshot(snapshot), (response, entry) =>
                {
                    if (BackendSession.State != BackendSessionState.Ready
                        || !ReferenceEquals(BackendSession.HandshakeResult, purchaseSession)
                        || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId)
                        throw new InvalidOperationException("The test energy purchase account changed.");
                    currencyManager.ApplyVerifiedTestEnergyPurchase(response, entry);
                }, () => BackendSession.State == BackendSessionState.Ready
                    && ReferenceEquals(BackendSession.HandshakeResult, purchaseSession)
                    && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == playerId, cancellationToken);
            return EnergyPurchaseResult.Success;
        }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409
            && error.ErrorCode == "TEST_ENERGY_FINAL_INSUFFICIENT_CURRENCY")
        {
            currencyManager.NotifyInsufficientCurrency(CurrencyKind.Gem);
            return EnergyPurchaseResult.InsufficientGems;
        }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409
            && error.ErrorCode == "TEST_ENERGY_FINAL_DAILY_LIMIT")
        {
            return EnergyPurchaseResult.DailyLimitReached;
        }
        catch (RemotePlayerApiException error) when (error.StatusCode == 409
            && error.ErrorCode == "TEST_ENERGY_FINAL_STORAGE_LIMIT")
        {
            return EnergyPurchaseResult.StorageLimitReached;
        }
    }

    internal async Task PrepareRewardedAdAsync(CancellationToken cancellationToken)
    {
        await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
        cancellationToken.ThrowIfCancellationRequested();
        CacheReferences();
        EnsureRequiredManagers();
        // A recovered server grant can replace runtime resources. Settle any
        // earlier save before the player starts a new ad.
        if (userProfileManager.HasPendingDevProgression || HasPendingSnapshotSave())
            await SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, cancellationToken);
    }

    bool HasPendingSnapshotSave()
    {
        snapshotSaveOutbox ??= new RemoteSnapshotSaveOutbox();
        return snapshotSaveOutbox.LoadAll(GetSnapshotPlayerId()).Count > 0;
    }

    static string GetSnapshotPlayerId()
    {
        string playerId = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        if (string.IsNullOrWhiteSpace(playerId))
            throw new InvalidOperationException("The backend session has no player ID for snapshot saving.");
        return playerId;
    }

    static bool IsSameSnapshotSession(RemoteGuestBootstrapResult expected, string playerId) =>
        expected != null && BackendSession.State == BackendSessionState.Ready
        && ReferenceEquals(BackendSession.HandshakeResult, expected)
        && string.Equals(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, playerId, StringComparison.Ordinal);

    RemoteEconomySnapshotResponse CreateRuntimeSnapshot(RemoteEconomySnapshotResponse previous)
    {
        CurrencyData currency = currencyManager.GetCurrentDataSnapshot();
        UserHeroCollectionData heroData = heroProgressManager.EnsureLoaded(heroManager.HeroDataSO);
        UserSkillCollectionData skillData = skillProgressManager.EnsureLoaded(skillManager.GetSkillDefinitions());
        UserStageProgressData stageData = stageProgressManager.EnsureLoaded();
        BoxProgressData boxData = boxProgressManager.GetRuntimeDataCopy();

        RemoteLegacyHeroProgressMigration heroes = RemoteEconomyProjection
            .CreateLegacyHeroProgressMigration(heroData);
        RemoteLegacySkillProgressMigration skills = RemoteEconomyProjection
            .CreateLegacySkillProgressMigration(skillData);
        RemoteLegacyStageProgressMigration stages = RemoteEconomyProjection
            .CreateLegacyStageProgressMigration(stageData);
        RemoteLegacyRuneMigration runeMigration = RemoteEconomyProjection
            .CreateLegacyRuneMigration(runeManager, heroData);

        long serverNow = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        RemoteEconomySnapshotResponse snapshot = new()
        {
            snapshotVersion = previous.snapshotVersion,
            contentVersion = previous.contentVersion,
            heroContentVersion = previous.heroContentVersion,
            skillContentVersion = previous.skillContentVersion,
            stageContentVersion = previous.stageContentVersion,
            boxContentVersion = previous.boxContentVersion,
            profileState = ClonePlayerState(previous.profileState
                ?? BackendSession.HandshakeResult?.Bootstrap?.state),
            wallet = new RemoteWalletState
            {
                version = previous.wallet?.version ?? 0,
                migrationVersion = previous.wallet?.migrationVersion,
                gold = Math.Max(0, currency.gold),
                gem = currency.gem,
                purchasedGemApplied = currencyManager.PurchasedGemApplied
            },
            resources = new RemoteResourceState
            {
                version = previous.resources?.version ?? 0,
                migrationVersion = previous.resources?.migrationVersion,
                normalKey = Math.Max(0, currency.normalKey),
                epicKey = Math.Max(0, currency.epicKey),
                dungeonKey = Math.Max(0, currency.dungeonKey),
                energy = Math.Max(0, currency.nowEnerge),
                energyPurchaseVersion = previous.resources?.energyPurchaseVersion ?? 0,
                energyPurchaseDayKey = currency.energyPurchaseDayKey,
                energyPurchasesToday = currency.energyPurchasesToday,
                energyAdVersion = previous.resources?.energyAdVersion ?? 0,
                energyAdDayKey = currency.energyAdDayKey,
                energyAdsClaimedToday = currency.energyAdsClaimedToday,
                rewardedAdVersion = previous.resources?.rewardedAdVersion ?? 0,
                rewardedAdClaims = currency.rewardedAdClaims,
                maxEnergy = Math.Max(1, previous.resources?.maxEnergy ?? 30),
                energyRecoverySeconds = Math.Max(1, previous.resources?.energyRecoverySeconds ?? 300),
                nextEnergyRecoveryAt = currency.nowEnerge >= currencyManager.MaxEnerge ? 0
                    : serverNow + Math.Max(0, (long)Math.Ceiling(currency.energeRecoveryTimeRemained)),
                serverNow = serverNow
            },
            heroes = new RemoteHeroState
            {
                version = previous.heroes?.version ?? 0,
                migrationVersion = previous.heroes?.migrationVersion,
                contentVersion = previous.heroes?.contentVersion,
                selectedHeroId = heroes.SelectedHeroId,
                heroes = heroes.Heroes
            },
            skills = new RemoteSkillState
            {
                version = previous.skills?.version ?? 0,
                migrationVersion = previous.skills?.migrationVersion,
                contentVersion = previous.skills?.contentVersion,
                skills = skills.Skills
            },
            stages = new RemoteStageState
            {
                version = previous.stages?.version ?? 0,
                migrationVersion = previous.stages?.migrationVersion,
                contentVersion = previous.stages?.contentVersion,
                stages = stages.Stages
            },
            activeStageRun = null,
            box = CreateRuntimeBoxSnapshot(previous.box, boxData),
            runes = CreateRuntimeRuneState(previous.runes, heroData, runeMigration.RuneInstances),
            runeInstances = runeMigration.RuneInstances,
            dailyDeals = FindFirstObjectByType<ShopManager>(FindObjectsInactive.Include)
                ?.GetDailyDealsSnapshot() ?? CloneDailyDeals(previous.dailyDeals)
        };

        UserProfileData profileData = userProfileManager.CurrentProfile;
        if (snapshot.profileState != null)
        {
            snapshot.profileState.profile = RemoteUserProfileProjection.FromLocal(
                profileData,
                previous.profileState?.profile);
        }

        return snapshot;
    }

    static RemoteBoxState CreateRuntimeBoxSnapshot(RemoteBoxState previous, BoxProgressData data)
    {
        List<RemoteBoxSkinProgress> skins = new();
        if (data.skins != null)
        {
            foreach (BoxSkinProgressData skin in data.skins)
            {
                if (skin == null || string.IsNullOrWhiteSpace(skin.skinId))
                {
                    continue;
                }

                skins.Add(new RemoteBoxSkinProgress
                {
                    skinId = skin.skinId.Trim(),
                    isUnlocked = skin.isUnlocked
                });
            }
        }

        return new RemoteBoxState
        {
            version = previous?.version ?? 0,
            migrationVersion = previous?.migrationVersion,
            contentVersion = previous?.contentVersion,
            level = BoxProgressManager.ClampLevel(data.level),
            selectedSkinId = data.selectedSkinId?.Trim() ?? string.Empty,
            skins = skins.ToArray()
        };
    }

    RemoteRuneState CreateRuntimeRuneState(
        RemoteRuneState previous,
        UserHeroCollectionData heroProgress,
        RemoteRuneInstance[] instances)
    {
        List<RemoteRuneHeroEligibility> eligibility = new();
        HashSet<string> ownedHeroIds = new(StringComparer.Ordinal);
        if (heroProgress?.heroes != null)
        {
            foreach (HeroProgressData hero in heroProgress.heroes)
            {
                if (hero == null || string.IsNullOrWhiteSpace(hero.heroId))
                {
                    continue;
                }

                string heroId = hero.heroId.Trim();
                eligibility.Add(new RemoteRuneHeroEligibility
                {
                    heroId = heroId,
                    isOwned = hero.isOwned,
                    level = Math.Max(1, hero.level)
                });

                if (hero.isOwned)
                {
                    ownedHeroIds.Add(heroId);
                }
            }
        }

        List<RemoteRuneEquipment> equipment = new();
        foreach (HeroRuneEquipData heroEquipment in runeManager.HeroRuneEquipData)
        {
            if (heroEquipment == null || string.IsNullOrWhiteSpace(heroEquipment.heroId))
            {
                continue;
            }

            string heroId = heroEquipment.heroId.Trim();
            if (!ownedHeroIds.Contains(heroId))
            {
                continue;
            }

            string[] slots = new string[RuneManager.MaxRuneSlotCount];
            for (int slotIndex = 0; slotIndex < slots.Length; slotIndex++)
            {
                OwnedRuneData equipped = heroEquipment.equippedRunes != null
                    && slotIndex < heroEquipment.equippedRunes.Length
                    ? heroEquipment.equippedRunes[slotIndex]
                    : null;
                slots[slotIndex] = equipped?.ownedRuneId ?? string.Empty;
            }

            equipment.Add(new RemoteRuneEquipment
            {
                heroId = heroId,
                slots = slots
            });
        }

        HashSet<string> inventoryDefinitions = new(StringComparer.Ordinal);
        if (instances != null)
        {
            foreach (RemoteRuneInstance instance in instances)
            {
                if (instance != null
                    && string.Equals(instance.location, RemoteRuneLocation.Inventory, StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace(instance.runeDefinitionId))
                {
                    inventoryDefinitions.Add(instance.runeDefinitionId);
                }
            }
        }

        int instanceCount = instances?.Length ?? 0;
        return new RemoteRuneState
        {
            version = previous?.version ?? 0,
            migrationVersion = previous?.migrationVersion,
            migrationStatus = "COMPLETE",
            migrationId = previous?.migrationId,
            sourceFingerprint = previous?.sourceFingerprint,
            expectedCount = instanceCount,
            uploadedCount = instanceCount,
            totalCount = instanceCount,
            inventoryStackCount = inventoryDefinitions.Count,
            heroEligibility = eligibility.ToArray(),
            equipment = equipment.ToArray()
        };
    }

    static RemotePlayerState ClonePlayerState(RemotePlayerState state)
    {
        if (state == null)
        {
            return null;
        }

        return new RemotePlayerState
        {
            playerId = state.playerId,
            schemaVersion = state.schemaVersion,
            version = state.version,
            storageMode = state.storageMode,
            newPlayerBaselineVersion = state.newPlayerBaselineVersion,
            tutorialEligibleVersion = state.tutorialEligibleVersion,
            profile = state.profile,
            profileMigrationVersion = state.profileMigrationVersion,
            firstLoginPlatform = state.firstLoginPlatform,
            firstLoginAt = state.firstLoginAt,
            lastLoginPlatform = state.lastLoginPlatform,
            lastClientVersion = state.lastClientVersion,
            lastClientBuild = state.lastClientBuild,
            lastClientEnvironment = state.lastClientEnvironment,
            lastDeviceModel = state.lastDeviceModel,
            lastRegion = state.lastRegion,
            lastLoginAt = state.lastLoginAt,
            createdAt = state.createdAt,
            updatedAt = state.updatedAt
        };
    }

    static RemoteDailyDealsState CloneDailyDeals(RemoteDailyDealsState state)
    {
        if (state == null)
        {
            return null;
        }

        return new RemoteDailyDealsState
        {
            schemaVersion = state.schemaVersion,
            dayKey = state.dayKey,
            randomSeed = state.randomSeed,
            randomItemIds = state.randomItemIds != null ? (string[])state.randomItemIds.Clone() : Array.Empty<string>(),
            purchasedItemIds = state.purchasedItemIds != null ? (string[])state.purchasedItemIds.Clone() : Array.Empty<string>()
        };
    }

    public static RemoteEconomyCoordinator GetOrCreate()
    {
        if (instance != null)
        {
            return instance;
        }

        instance = FindFirstObjectByType<RemoteEconomyCoordinator>(FindObjectsInactive.Include);
        if (instance != null)
        {
            return instance;
        }

        GameObject coordinatorObject = new(nameof(RemoteEconomyCoordinator));
        instance = coordinatorObject.AddComponent<RemoteEconomyCoordinator>();
        DontDestroyOnLoad(coordinatorObject);
        return instance;
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        CacheReferences();
    }

    void OnDestroy()
    {
        snapshotStore?.Dispose();
        snapshotStore = null;
        if (instance == this)
        {
            instance = null;
        }

        syncService?.Dispose();
        syncService = null;
    }

    void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            wasInBackground = true;
            return;
        }

        if (wasInBackground)
        {
            wasInBackground = false;
            RequestForegroundSynchronization();
        }
    }

    void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            wasInBackground = true;
            if (HasPendingStageRewards && loadoutTransitionDepth == 0)
                _ = FlushLoadoutSaveAsync();
            return;
        }

        if (wasInBackground)
        {
            wasInBackground = false;
            RequestForegroundSynchronization();
        }
    }

    public async Task<RemoteEconomySyncResult> InitializeFromLoadedManagersAsync(
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager,
        CancellationToken cancellationToken = default)
    {
        return await InitializeFromLoadedManagersAsync(
            targetCurrencyManager,
            targetHeroManager,
            targetHeroProgressManager,
            targetRuneManager,
            targetUserProfileManager,
            targetSkillManager: null,
            targetSkillProgressManager: null,
            targetStageProgressManager: null,
            targetBoxProgressManager: null,
            cancellationToken);
    }

    /// <summary>
    /// Initializes a newly server-created player from the entry-gate snapshot.
    /// This is intentionally separate from the legacy migration method above:
    /// it must never inspect or upload a device's prior JSON files.
    /// </summary>
    public async Task<RemoteEconomySyncResult> InitializeFromServerBootstrapAsync(
        RemoteEconomySnapshotResponse serverSnapshot,
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager,
        SkillManager targetSkillManager,
        SkillProgressManager targetSkillProgressManager,
        StageProgressManager targetStageProgressManager,
        BoxProgressManager targetBoxProgressManager,
        CancellationToken cancellationToken = default)
    {
        if (!BackendSession.UsesServerOnlyStorage)
        {
            throw new InvalidOperationException(
                "Server-bootstrap initialization is reserved for server-only player storage.");
        }

        if (serverSnapshot == null)
        {
            throw new ArgumentNullException(nameof(serverSnapshot));
        }

        BindManagers(
            targetCurrencyManager,
            targetHeroManager,
            targetHeroProgressManager,
            targetRuneManager,
            targetUserProfileManager,
            targetSkillManager,
            targetSkillProgressManager,
            targetStageProgressManager,
            targetBoxProgressManager);
        EnsureServerBootstrapManagers();

        if (initialized && syncService?.CurrentSnapshot != null)
        {
            return new RemoteEconomySyncResult(
                RemoteEconomySyncStatus.Ready,
                syncService.CurrentSnapshot,
                false);
        }

        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsConfigured)
        {
            throw new InvalidOperationException(
                "Configured backend settings are required for server-bootstrap initialization.");
        }

        syncService ??= new RemoteEconomySyncService(settings);
        RemoteEconomySyncResult result = syncService.AdoptServerBootstrapSnapshot(serverSnapshot);
        await ApplySnapshotAndPersistAsync(serverSnapshot, cancellationToken);
        pendingStageRewards.Clear();
        batchingStageRewards = false;
        loadoutConflict = false;
        loadoutDirty = false;
        initialized = true;

        Debug.Log(
            $"[RemoteEconomy] server bootstrap applied. walletVersion={serverSnapshot.wallet?.version}, " +
            $"resourceVersion={serverSnapshot.resources?.version}, " +
            $"heroVersion={serverSnapshot.heroes?.version}, skillVersion={serverSnapshot.skills?.version}, " +
            $"stageVersion={serverSnapshot.stages?.version}, boxVersion={serverSnapshot.box?.version}, " +
            $"runeVersion={serverSnapshot.runes?.version}.",
            this);
        return result;
    }

    public async Task<RemoteEconomySyncResult> InitializeFromLoadedManagersAsync(
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager,
        SkillManager targetSkillManager,
        SkillProgressManager targetSkillProgressManager,
        StageProgressManager targetStageProgressManager,
        BoxProgressManager targetBoxProgressManager,
        CancellationToken cancellationToken = default)
    {
        // A server-only identity has no local migration source. Even callers
        // that predate the server-only rollout must consume the entry-gate
        // snapshot rather than accidentally upload or read JSON data.
        if (BackendSession.UsesServerOnlyStorage)
        {
            return await InitializeFromServerBootstrapAsync(
                BackendSession.GetServerOnlyEconomySnapshotOrThrow(),
                targetCurrencyManager,
                targetHeroManager,
                targetHeroProgressManager,
                targetRuneManager,
                targetUserProfileManager,
                targetSkillManager,
                targetSkillProgressManager,
                targetStageProgressManager,
                targetBoxProgressManager,
                cancellationToken);
        }

        if (!IsEnabledForCurrentBuild)
        {
            return null;
        }

        BindManagers(
            targetCurrencyManager,
            targetHeroManager,
            targetHeroProgressManager,
            targetRuneManager,
            targetUserProfileManager,
            targetSkillManager,
            targetSkillProgressManager,
            targetStageProgressManager,
            targetBoxProgressManager);

        if (initialized && syncService?.CurrentSnapshot != null)
        {
            return new RemoteEconomySyncResult(
                RemoteEconomySyncStatus.Ready,
                syncService.CurrentSnapshot,
                false);
        }

        if (initializationTask == null)
        {
            initializationTask = InitializeCoreAsync(cancellationToken);
        }

        try
        {
            return await initializationTask;
        }
        finally
        {
            if (initializationTask != null && initializationTask.IsCompleted)
            {
                initializationTask = null;
            }
        }
    }

    public async Task<RemoteEconomyCommandResult> RenameProfileAsync(
        string displayName,
        CancellationToken cancellationToken = default)
    {
        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.RenameProfileAsync(displayName, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> SellRuneAsync(
        string ownedRuneId,
        CancellationToken cancellationToken = default)
    {
        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.SellRuneAsync(ownedRuneId, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> EquipRuneAsync(
        string ownedRuneId,
        string heroId,
        int slotIndex,
        CancellationToken cancellationToken = default)
    {
        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.EquipRuneAsync(
            ownedRuneId,
            heroId,
            slotIndex,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> UnequipRuneAsync(
        string heroId,
        int slotIndex,
        CancellationToken cancellationToken = default)
    {
        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.UnequipRuneAsync(
            heroId,
            slotIndex,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> PurchaseHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        if (!IsHeroProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_HERO_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.PurchaseHeroAsync(heroId, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> UpgradeHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        if (!IsHeroProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_HERO_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.UpgradeHeroAsync(heroId, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> SelectHeroAsync(
        string heroId,
        CancellationToken cancellationToken = default)
    {
        if (!IsHeroProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_HERO_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.SelectHeroAsync(heroId, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> UpgradeBoxAsync(
        CancellationToken cancellationToken = default)
    {
        if (!IsBoxProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_BOX_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.UpgradeBoxAsync(cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> SelectBoxSkinAsync(
        string skinId,
        CancellationToken cancellationToken = default)
    {
        if (!IsBoxProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_BOX_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.SelectBoxSkinAsync(skinId, cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> StartStageRunAsync(
        int stageNumber,
        int stageLevel,
        CancellationToken cancellationToken = default)
    {
        if (!IsStageProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_STAGE_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.StartStageRunAsync(
            stageNumber,
            stageLevel,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> CompleteStageAsync(
        string runId,
        int healthPermille,
        CancellationToken cancellationToken = default)
    {
        if (!IsStageProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_STAGE_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.CompleteStageAsync(
            runId,
            healthPermille,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> ClaimStageRewardAsync(
        int stageNumber,
        int stageLevel,
        int boxIndex,
        CancellationToken cancellationToken = default)
    {
        if (!IsStageProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_STAGE_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.ClaimStageRewardAsync(
            stageNumber,
            stageLevel,
            boxIndex,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    public async Task<RemoteEconomyCommandResult> AbandonStageRunAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        if (!IsStageProgressEnabledForCurrentBuild)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_STAGE_PROGRESS_DISABLED", null);
        }

        RemoteEconomySyncResult initialization = await EnsureInitializedForCommandAsync(cancellationToken);
        if (initialization == null)
        {
            return RemoteEconomyCommandResult.Failure("REMOTE_ECONOMY_DISABLED", null);
        }

        RemoteEconomyCommandResult result = await syncService.AbandonStageRunAsync(
            runId,
            cancellationToken);
        if (result.Snapshot != null)
        {
            await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        }

        return result;
    }

    void RequestForegroundSynchronization()
    {
        if (IsDeferredSnapshotSaveEnabled && loadoutDirty && !loadoutConflict)
            loadoutSaveAt = Time.realtimeSinceStartupAsDouble + 1;
        if (foregroundSynchronizationTask != null && !foregroundSynchronizationTask.IsCompleted)
        {
            return;
        }

        foregroundSynchronizationTask = SynchronizeAfterForegroundAsync();
    }

    async Task SynchronizeAfterForegroundAsync()
    {
        if (IsDeferredSnapshotSaveEnabled
            || !initialized
            || syncService == null
            || !IsEnabledForCurrentBuild)
        {
            return;
        }

        try
        {
            RemoteEconomySnapshotResponse snapshot = await syncService.SynchronizeAsync();
            await ApplySnapshotAndPersistAsync(snapshot, CancellationToken.None);
            Debug.Log(
                $"[RemoteEconomy] foreground sync completed. walletVersion={snapshot.wallet?.version}, " +
                $"resourceVersion={snapshot.resources?.version}, " +
                $"heroVersion={snapshot.heroes?.version}, skillVersion={snapshot.skills?.version}, " +
                $"stageVersion={snapshot.stages?.version}, boxVersion={snapshot.box?.version}, " +
                $"runeVersion={snapshot.runes?.version}.",
                this);
        }
        catch (Exception exception)
        {
            // Foreground refresh is an optimization and recovery point, not a
            // reason to discard already server-confirmed live state (or the
            // legacy cache used by pre-SERVER_ONLY_V1 accounts).
            Debug.LogWarning(
                $"[RemoteEconomy] foreground sync failed; the next command will retry or resolve a conflict. {exception.Message}",
                this);
        }
    }

    async Task<RemoteEconomySyncResult> EnsureInitializedForCommandAsync(
        CancellationToken cancellationToken)
    {
        if (!IsEnabledForCurrentBuild)
        {
            return null;
        }

        CacheReferences();
        return await InitializeFromLoadedManagersAsync(
            currencyManager,
            heroManager,
            heroProgressManager,
            runeManager,
            userProfileManager,
            skillManager,
            skillProgressManager,
            stageProgressManager,
            boxProgressManager,
            cancellationToken);
    }

    async Task<RemoteEconomySyncResult> InitializeCoreAsync(CancellationToken cancellationToken)
    {
        EnsureRequiredManagers();
        settings ??= ProjectSBackendSettings.LoadFromResources();
        if (settings == null || !settings.IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild)
        {
            throw new InvalidOperationException("Remote wallet/rune ownership is not configured for this build.");
        }

        // Profile's existing explicit migration stays intentionally narrow. It
        // must complete before RenameProfile can atomically couple it to wallet.
        using (RemoteUserProfileSyncService profileSync = new(settings))
        {
            await profileSync.InitializeAsync(
                userProfileManager.CurrentProfile,
                BackendSession.HandshakeResult?.Bootstrap?.state,
                cancellationToken);
        }
        await userProfileManager.SaveAsync(cancellationToken);

        UserHeroCollectionData localHeroes = heroProgressManager.EnsureLoaded(heroManager.HeroDataSO);
        RemoteLegacyHeroProgressMigration localHeroProgress =
            RemoteEconomyProjection.CreateLegacyHeroProgressMigration(localHeroes);
        RemoteLegacyRuneMigration localRunes = RemoteEconomyProjection.CreateLegacyRuneMigration(
            runeManager,
            localHeroes);
        CurrencyData localWallet = currencyManager.GetCurrentDataSnapshot();

        RemoteLegacySkillProgressMigration localSkills = null;
        RemoteLegacyStageProgressMigration localStages = null;
        if (IsSkillProgressEnabledForCurrentBuild)
        {
            UserSkillCollectionData localSkillProgress = skillProgressManager.EnsureLoaded(
                skillManager.GetSkillDefinitions());
            localSkills = RemoteEconomyProjection.CreateLegacySkillProgressMigration(localSkillProgress);
        }

        if (IsStageProgressEnabledForCurrentBuild)
        {
            UserStageProgressData localStageProgress = stageProgressManager.EnsureLoaded();
            localStages = RemoteEconomyProjection.CreateLegacyStageProgressMigration(localStageProgress);
        }

        syncService ??= new RemoteEconomySyncService(settings);
        RemoteEconomySyncResult result = await syncService.InitializeAsync(
            localWallet,
            localHeroProgress,
            localRunes,
            localSkills,
            localStages,
            IsSkillProgressEnabledForCurrentBuild,
            IsStageProgressEnabledForCurrentBuild,
            cancellationToken);
        if (result.Status == RemoteEconomySyncStatus.RevisionConflict)
        {
            throw new InvalidOperationException(
                "A newer server economy state won the migration revision conflict. Reload before retrying.");
        }

        await ApplySnapshotAndPersistAsync(result.Snapshot, cancellationToken);
        initialized = true;
        Debug.Log(
            $"[RemoteEconomy] status={result.Status}, walletVersion={result.Snapshot?.wallet?.version}, " +
            $"resourceVersion={result.Snapshot?.resources?.version}, " +
            $"heroVersion={result.Snapshot?.heroes?.version}, " +
            $"skillVersion={result.Snapshot?.skills?.version}, stageVersion={result.Snapshot?.stages?.version}, " +
            $"runeVersion={result.Snapshot?.runes?.version}, replayed={result.Replayed}.",
            this);
        return result;
    }

    Task ApplySnapshotAndPersistAsync(RemoteEconomySnapshotResponse snapshot, CancellationToken cancellationToken)
        => ApplySnapshotAndPersistAsync(snapshot, cancellationToken, false);

    async Task ApplySnapshotAndPersistAsync(
        RemoteEconomySnapshotResponse snapshot,
        CancellationToken cancellationToken,
        bool preserveBoxRuntime)
    {
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        IsApplyingSnapshot = true;
        try
        {
            // SERVER_ONLY_V1 intentionally has no local player-data cache. Startup
            // data is projected into the live managers; configured /save-all
            // events are the only write boundary for this mode.
            bool shouldPersistLegacyLocalCache = !BackendSession.UsesServerOnlyStorage;

            if (snapshot.profileState != null)
            {
                userProfileManager.ApplyAuthoritativeProfile(snapshot.profileState);
                if (shouldPersistLegacyLocalCache)
                {
                    await userProfileManager.SaveAsync(cancellationToken);
                }
            }

            if (snapshot.wallet != null)
            {
                currencyManager.ApplyAuthoritativeWallet(snapshot.wallet);
                if (shouldPersistLegacyLocalCache)
                {
                    await currencyManager.SaveAsync(cancellationToken);
                }
            }

            // RESOURCE_STATE has no legacy migration source. New server-only
            // players therefore project it immediately, while pre-existing
            // internal-test accounts keep their local key/energy cache until a
            // dedicated resource rollout switch is introduced.
            if ((BackendSession.UsesServerOnlyStorage
                    || !string.IsNullOrEmpty(snapshot.dailyLogin?.lastClaimDayKey))
                && snapshot.resources != null)
            {
                currencyManager.ApplyAuthoritativeResources(snapshot.resources);
            }

            if ((BackendSession.UsesServerOnlyStorage
                    || RemoteEconomyProjection.IsHeroMigrationComplete(snapshot.heroes))
                && snapshot.heroes != null)
            {
                heroProgressManager.ApplyAuthoritativeHeroSnapshot(snapshot.heroes, heroManager.HeroDataSO);
                heroManager.TrySetSelectedHeroId(snapshot.heroes.selectedHeroId, applyNow: false);
                heroManager.ApplySelectedHeroData();
                if (shouldPersistLegacyLocalCache)
                {
                    await heroProgressManager.SaveAsync(heroManager.HeroDataSO, cancellationToken);
                }
            }

            if ((BackendSession.UsesServerOnlyStorage
                    || RemoteEconomyProjection.IsRuneMigrationComplete(snapshot.runes))
                && snapshot.runes != null)
            {
                runeManager.ApplyAuthoritativeRuneSnapshot(
                    snapshot.runes,
                    snapshot.runeInstances ?? Array.Empty<RemoteRuneInstance>());
                if (shouldPersistLegacyLocalCache)
                {
                    await runeManager.SaveAsync(cancellationToken);
                }
            }

            if ((BackendSession.UsesServerOnlyStorage
                    || IsSkillProgressEnabledForCurrentBuild)
                && (BackendSession.UsesServerOnlyStorage
                    || RemoteEconomyProjection.IsSkillMigrationComplete(snapshot.skills))
                && snapshot.skills != null)
            {
                skillProgressManager.ApplyAuthoritativeSkillSnapshot(
                    snapshot.skills,
                    skillManager.GetSkillDefinitions());
                skillManager.ApplyUserProgressOwnership(
                    skillProgressManager.EnsureLoaded(skillManager.GetSkillDefinitions()));
                if (shouldPersistLegacyLocalCache)
                {
                    await skillProgressManager.SaveAsync(skillManager.GetSkillDefinitions(), cancellationToken);
                }
                skillProgressManager.ApplyUnlockedMilestoneEffects(
                    skillManager.GetSkillDefinitions(),
                    skillManager);
            }

            if ((BackendSession.UsesServerOnlyStorage
                    || IsStageProgressEnabledForCurrentBuild)
                && (BackendSession.UsesServerOnlyStorage
                    || RemoteEconomyProjection.IsStageMigrationComplete(snapshot.stages))
                && snapshot.stages != null)
            {
                stageProgressManager.ApplyAuthoritativeStageSnapshot(snapshot.stages);
                if (shouldPersistLegacyLocalCache)
                {
                    await stageProgressManager.SaveAsync(cancellationToken);
                }
            }

            if (!preserveBoxRuntime && (BackendSession.UsesServerOnlyStorage || IsBoxProgressEnabledForCurrentBuild)
                && snapshot.box != null)
            {
                boxProgressManager.ApplyAuthoritativeBoxSnapshot(snapshot.box);
                // The Box aggregate is already durable on the backend. Even for a
                // legacy internal tester that has opted into this slice, do not
                // re-create a competing box_progress.json source of truth.
            }

            if (IsDeferredSnapshotSaveEnabled && snapshot.dailyDeals != null)
            {
                FindFirstObjectByType<ShopManager>(FindObjectsInactive.Include)
                    ?.ApplyRemoteDailyDealsSnapshot(snapshot.dailyDeals);
            }
        }
        finally
        {
            IsApplyingSnapshot = false;
            RewardNotificationService.Invalidate();
        }
    }

    void BindManagers(
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager,
        SkillManager targetSkillManager,
        SkillProgressManager targetSkillProgressManager,
        StageProgressManager targetStageProgressManager,
        BoxProgressManager targetBoxProgressManager)
    {
        if (targetCurrencyManager != null) currencyManager = targetCurrencyManager;
        if (targetHeroManager != null) heroManager = targetHeroManager;
        if (targetHeroProgressManager != null) heroProgressManager = targetHeroProgressManager;
        if (targetRuneManager != null) runeManager = targetRuneManager;
        if (targetUserProfileManager != null) userProfileManager = targetUserProfileManager;
        if (targetSkillManager != null) skillManager = targetSkillManager;
        if (targetSkillProgressManager != null) skillProgressManager = targetSkillProgressManager;
        if (targetStageProgressManager != null) stageProgressManager = targetStageProgressManager;
        if (targetBoxProgressManager != null) boxProgressManager = targetBoxProgressManager;
        CacheReferences();
    }

    void CacheReferences()
    {
        // The coordinator survives Main -> BackendStartup -> Main. Destroyed
        // Unity objects are CLR-non-null, so ??= would retain the unloaded scene.
        if (currencyManager == null) currencyManager = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        if (heroManager == null) heroManager = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        if (heroProgressManager == null) heroProgressManager = FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        if (runeManager == null) runeManager = FindFirstObjectByType<RuneManager>(FindObjectsInactive.Include);
        if (userProfileManager == null) userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (skillManager == null) skillManager = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        if (skillProgressManager == null) skillProgressManager = FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        if (stageProgressManager == null) stageProgressManager = FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        if (boxProgressManager == null) boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
    }

    void EnsureRequiredManagers()
    {
        CacheReferences();
        if (currencyManager == null
            || heroManager == null
            || heroProgressManager == null
            || runeManager == null
            || userProfileManager == null)
        {
            throw new InvalidOperationException(
                "Wallet/rune/hero remote ownership requires CurrencyManager, HeroManager, HeroProgressManager, RuneManager, and UserProfileManager.");
        }

        if (IsSkillProgressEnabledForCurrentBuild && (skillManager == null || skillProgressManager == null))
        {
            throw new InvalidOperationException(
                "Remote Skill ownership requires SkillManager and SkillProgressManager.");
        }

        if (IsStageProgressEnabledForCurrentBuild && stageProgressManager == null)
        {
            throw new InvalidOperationException(
                "Remote Stage ownership requires StageProgressManager.");
        }

        if (IsBoxProgressEnabledForCurrentBuild && boxProgressManager == null)
        {
            throw new InvalidOperationException(
                "Remote Box ownership requires BoxProgressManager.");
        }
    }

    void EnsureServerBootstrapManagers()
    {
        CacheReferences();
        if (currencyManager == null
            || heroManager == null
            || heroProgressManager == null
            || runeManager == null
            || userProfileManager == null
            || skillManager == null
            || skillProgressManager == null
            || stageProgressManager == null
            || boxProgressManager == null)
        {
            throw new InvalidOperationException(
                "Server-bootstrap initialization requires every gameplay data manager.");
        }
    }
}
