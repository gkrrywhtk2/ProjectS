using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Unity-facing bridge for the narrow wallet/rune ownership rollout.  It
/// gathers already-loaded local migration sources, delegates all mutations to
/// <see cref="RemoteEconomySyncService"/>, and writes only server-confirmed
/// values back to the existing JSON cache.
/// </summary>
public sealed class RemoteEconomyCoordinator : MonoBehaviour
{
    static RemoteEconomyCoordinator instance;

    ProjectSBackendSettings settings;
    RemoteEconomySyncService syncService;
    Task<RemoteEconomySyncResult> initializationTask;
    bool initialized;

    CurrencyManager currencyManager;
    HeroManager heroManager;
    HeroProgressManager heroProgressManager;
    RuneManager runeManager;
    UserProfileManager userProfileManager;

    public static bool IsEnabledForCurrentBuild
    {
        get
        {
            ProjectSBackendSettings currentSettings = ProjectSBackendSettings.LoadFromResources();
            return BackendSession.State == BackendSessionState.Ready
                && currentSettings != null
                && currentSettings.IsRemoteWalletAndRuneOwnershipEnabledForCurrentBuild;
        }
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
        if (instance == this)
        {
            instance = null;
        }

        syncService?.Dispose();
        syncService = null;
    }

    public async Task<RemoteEconomySyncResult> InitializeFromLoadedManagersAsync(
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabledForCurrentBuild)
        {
            return null;
        }

        BindManagers(
            targetCurrencyManager,
            targetHeroManager,
            targetHeroProgressManager,
            targetRuneManager,
            targetUserProfileManager);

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
        RemoteLegacyRuneMigration localRunes = RemoteEconomyProjection.CreateLegacyRuneMigration(
            runeManager,
            localHeroes);
        CurrencyData localWallet = currencyManager.GetCurrentDataSnapshot();

        syncService ??= new RemoteEconomySyncService(settings);
        RemoteEconomySyncResult result = await syncService.InitializeAsync(
            localWallet,
            localRunes,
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

        if (snapshot.profileState != null)
        {
            userProfileManager.ApplyAuthoritativeProfile(snapshot.profileState);
            await userProfileManager.SaveAsync(cancellationToken);
        }

        if (snapshot.wallet != null)
        {
            currencyManager.ApplyAuthoritativeWallet(snapshot.wallet);
            await currencyManager.SaveAsync(cancellationToken);
        }

        if (RemoteEconomyProjection.IsRuneMigrationComplete(snapshot.runes))
        {
            runeManager.ApplyAuthoritativeRuneSnapshot(snapshot.runes, snapshot.runeInstances);
            await runeManager.SaveAsync(cancellationToken);
        }
    }

    void BindManagers(
        CurrencyManager targetCurrencyManager,
        HeroManager targetHeroManager,
        HeroProgressManager targetHeroProgressManager,
        RuneManager targetRuneManager,
        UserProfileManager targetUserProfileManager)
    {
        currencyManager ??= targetCurrencyManager;
        heroManager ??= targetHeroManager;
        heroProgressManager ??= targetHeroProgressManager;
        runeManager ??= targetRuneManager;
        userProfileManager ??= targetUserProfileManager;
        CacheReferences();
    }

    void CacheReferences()
    {
        currencyManager ??= FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        heroManager ??= FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        heroProgressManager ??= FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        runeManager ??= FindFirstObjectByType<RuneManager>(FindObjectsInactive.Include);
        userProfileManager ??= FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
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
                "Wallet/rune remote ownership requires CurrencyManager, HeroManager, HeroProgressManager, RuneManager, and UserProfileManager.");
        }
    }
}
