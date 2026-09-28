using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Unity-facing bridge for the staged economy ownership rollout. It delegates
/// mutations to <see cref="RemoteEconomySyncService"/> and projects only
/// server-confirmed values into gameplay managers. Legacy migration sessions
/// may still update a local cache; SERVER_ONLY_V1 never does.
/// </summary>
public sealed class RemoteEconomyCoordinator : MonoBehaviour
{
    static RemoteEconomyCoordinator instance;

    ProjectSBackendSettings settings;
    RemoteEconomySyncService syncService;
    Task<RemoteEconomySyncResult> initializationTask;
    Task foregroundSynchronizationTask;
    bool initialized;
    bool wasInBackground;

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
            // A SERVER_ONLY_V1 player has already passed the required
            // authenticated bootstrap. Its wallet/rune data must never fall
            // back to the internal-tester local ownership switch.
            if (BackendSession.UsesServerOnlyStorage)
            {
                return true;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild;
        }
    }

    public static bool IsHeroProgressEnabledForCurrentBuild
    {
        get
        {
            if (BackendSession.UsesServerOnlyStorage)
            {
                return true;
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
            if (BackendSession.UsesServerOnlyStorage)
            {
                return true;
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
            if (BackendSession.UsesServerOnlyStorage)
            {
                return true;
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
            if (BackendSession.UsesServerOnlyStorage)
            {
                return true;
            }

            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteBoxProgressOwnershipEnabledForCurrentBuild;
        }
    }

    public RemoteStageRun ActiveStageRun => syncService?.CurrentSnapshot?.activeStageRun;
    public RemoteEconomySnapshotResponse CurrentSnapshot => syncService?.CurrentSnapshot;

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
        if (foregroundSynchronizationTask != null && !foregroundSynchronizationTask.IsCompleted)
        {
            return;
        }

        foregroundSynchronizationTask = SynchronizeAfterForegroundAsync();
    }

    async Task SynchronizeAfterForegroundAsync()
    {
        if (!initialized || syncService == null || !IsEnabledForCurrentBuild)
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

    async Task ApplySnapshotAndPersistAsync(
        RemoteEconomySnapshotResponse snapshot,
        CancellationToken cancellationToken)
    {
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        // SERVER_ONLY_V1 intentionally has no local player-data cache. The
        // snapshot is projected into the live managers only; an authenticated
        // command or a later full /economy read is the durable source of truth.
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
        if (BackendSession.UsesServerOnlyStorage && snapshot.resources != null)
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

        if ((BackendSession.UsesServerOnlyStorage || IsBoxProgressEnabledForCurrentBuild)
            && snapshot.box != null)
        {
            boxProgressManager.ApplyAuthoritativeBoxSnapshot(snapshot.box);
            // The Box aggregate is already durable on the backend. Even for a
            // legacy internal tester that has opted into this slice, do not
            // re-create a competing box_progress.json source of truth.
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
        currencyManager ??= targetCurrencyManager;
        heroManager ??= targetHeroManager;
        heroProgressManager ??= targetHeroProgressManager;
        runeManager ??= targetRuneManager;
        userProfileManager ??= targetUserProfileManager;
        skillManager ??= targetSkillManager;
        skillProgressManager ??= targetSkillProgressManager;
        stageProgressManager ??= targetStageProgressManager;
        boxProgressManager ??= targetBoxProgressManager;
        CacheReferences();
    }

    void CacheReferences()
    {
        currencyManager ??= FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        heroManager ??= FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        heroProgressManager ??= FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        runeManager ??= FindFirstObjectByType<RuneManager>(FindObjectsInactive.Include);
        userProfileManager ??= FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        skillManager ??= FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        skillProgressManager ??= FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        stageProgressManager ??= FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        boxProgressManager ??= FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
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
