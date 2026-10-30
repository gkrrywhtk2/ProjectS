using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

[Flags]
public enum PlayerDataDomain
{
    None = 0,
    Wallet = 1 << 0,
    Heroes = 1 << 1,
    Runes = 1 << 2,
    Skills = 1 << 3,
    Box = 1 << 4,
    Profile = 1 << 5,
    Stages = 1 << 6,
    All = Wallet | Heroes | Runes | Skills | Box | Profile | Stages
}

public enum PlayerDataOperation
{
    Load,
    Save
}

/// <summary>
/// The outcome of one player-data read or write attempt.  Remote stores can use
/// the same result to show an offline state or schedule a later reconciliation.
/// </summary>
public sealed class PlayerDataOperationResult
{
    public PlayerDataOperation Operation { get; }
    public PlayerDataDomain Domains { get; }
    public bool IsSuccess { get; }
    public int AttemptCount { get; }
    public Exception Exception { get; }

    public PlayerDataOperationResult(
        PlayerDataOperation operation,
        PlayerDataDomain domains,
        bool isSuccess,
        int attemptCount,
        Exception exception = null)
    {
        Operation = operation;
        Domains = domains;
        IsSuccess = isSuccess;
        AttemptCount = attemptCount;
        Exception = exception;
    }
}

/// <summary>
/// Owns the persistence boundary between gameplay state and a data store.
/// UI and presentation code should request a domain save here instead of
/// knowing which JSON file holds that domain.
/// </summary>
public class PlayerDataCoordinator : MonoBehaviour
{
    [Header("Data Managers")]
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private BoxProgressManager boxProgressManager;
    [SerializeField] private UserProfileManager userProfileManager;
    [SerializeField] private StageProgressManager stageProgressManager;
    [SerializeField] private BoxSkinUnlockService boxSkinUnlockService;

    [Header("Retry")]
    [SerializeField, Min(1)] private int maxOperationAttempts = 3;
    [SerializeField, Min(0f)] private float retryDelaySeconds = 0.25f;

    readonly SemaphoreSlim operationGate = new(1, 1);
    bool hasLoggedDeferredSnapshotSave;

    public event Action<PlayerDataOperationResult> LoadCompleted;
    public event Action<PlayerDataOperationResult> SaveCompleted;

    void Awake()
    {
        CacheReferences();
    }

    public static PlayerDataCoordinator GetOrCreate()
    {
        PlayerDataCoordinator coordinator = FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include);
        if (coordinator != null)
        {
            return coordinator;
        }

        GameObject coordinatorObject = new(nameof(PlayerDataCoordinator));
        return coordinatorObject.AddComponent<PlayerDataCoordinator>();
    }

    public static bool TryRequestSave(PlayerDataDomain domains = PlayerDataDomain.All)
    {
        if (PlayerAccountReset.IsBlocking || domains == PlayerDataDomain.None)
        {
            return false;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            if ((domains & (PlayerDataDomain.Heroes | PlayerDataDomain.Runes)) != 0)
                RemoteEconomyCoordinator.GetOrCreate().RequestLoadoutSave();
            return true;
        }

        PlayerDataCoordinator coordinator = FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include);
        if (coordinator == null)
        {
            return false;
        }

        coordinator.RequestSave(domains);
        return true;
    }

    public static bool TryRequestServerSnapshotSave(RemotePlayerSnapshotSaveTrigger trigger)
    {
        if (!RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return false;
        }

        RemoteEconomyCoordinator.GetOrCreate().RequestSaveAllAtTrigger(trigger);
        return true;
    }

    public static async Task RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger trigger)
    {
        if (!RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        await RemoteEconomyCoordinator.GetOrCreate().RequestSaveAllAtTriggerAsync(trigger);
        await PlayLoading.WaitUntilHiddenAsync();
    }

    public static bool TryRequestExplicitServerSnapshotSave()
    {
        return TryRequestServerSnapshotSave(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
    }

    public static bool TryRequestLoad(PlayerDataDomain domains = PlayerDataDomain.All)
    {
        if (domains == PlayerDataDomain.None)
        {
            return false;
        }

        PlayerDataCoordinator coordinator = FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include);
        if (coordinator == null)
        {
            return false;
        }

        coordinator.RequestLoad(domains);
        return true;
    }

    public void RequestLoad(PlayerDataDomain domains = PlayerDataDomain.All)
    {
        if (domains != PlayerDataDomain.None)
        {
            _ = LoadAsync(domains);
        }
    }

    public void RequestSave(PlayerDataDomain domains = PlayerDataDomain.All)
    {
        if (!PlayerAccountReset.IsBlocking && domains != PlayerDataDomain.None)
        {
            _ = SaveAsync(domains);
        }
    }

    public async Task<PlayerDataOperationResult> LoadAsync(
        PlayerDataDomain domains = PlayerDataDomain.All,
        CancellationToken cancellationToken = default)
    {
        PlayerDataOperationResult result = await ExecuteAsync(
            PlayerDataOperation.Load,
            domains,
            token => LoadDomainsAsync(domains, token),
            cancellationToken);
        NotifyCompleted(LoadCompleted, result);
        return result;
    }

    public async Task<PlayerDataOperationResult> SaveAsync(
        PlayerDataDomain domains = PlayerDataDomain.All,
        CancellationToken cancellationToken = default)
    {
        PlayerAccountReset.ThrowIfBlocked();
        PlayerDataOperationResult result = await ExecuteAsync(
            PlayerDataOperation.Save,
            domains,
            token => SaveDomainsAsync(domains, token),
            cancellationToken);
        NotifyCompleted(SaveCompleted, result);
        return result;
    }

    public void CacheReferences()
    {
        // Also replace Unity references whose native scene objects were destroyed.
        if (currencyManager == null) currencyManager = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        if (heroManager == null) heroManager = FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        if (heroProgressManager == null) heroProgressManager = FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        if (runeManager == null) runeManager = FindFirstObjectByType<RuneManager>(FindObjectsInactive.Include);
        if (skillManager == null) skillManager = FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        if (skillProgressManager == null) skillProgressManager = FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        if (boxProgressManager == null) boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        if (userProfileManager == null) userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        if (stageProgressManager == null) stageProgressManager = FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        if (boxSkinUnlockService == null) boxSkinUnlockService = FindFirstObjectByType<BoxSkinUnlockService>(FindObjectsInactive.Include);
    }

    void EnsureManagersFor(PlayerDataDomain domains)
    {
        CacheReferences();

        if (Includes(domains, PlayerDataDomain.Heroes) && heroProgressManager == null)
        {
            heroProgressManager = new GameObject(nameof(HeroProgressManager)).AddComponent<HeroProgressManager>();
        }

        if (Includes(domains, PlayerDataDomain.Skills) && skillProgressManager == null)
        {
            skillProgressManager = new GameObject(nameof(SkillProgressManager)).AddComponent<SkillProgressManager>();
        }

        bool needsStageOrBox = Includes(domains, PlayerDataDomain.Stages)
            || Includes(domains, PlayerDataDomain.Box);
        if (needsStageOrBox)
        {
            if (stageProgressManager == null)
            {
                stageProgressManager = new GameObject(nameof(StageProgressManager)).AddComponent<StageProgressManager>();
            }

            if (boxProgressManager == null)
            {
                boxProgressManager = new GameObject(nameof(BoxProgressManager)).AddComponent<BoxProgressManager>();
            }

            if (boxSkinUnlockService == null)
            {
                boxSkinUnlockService = new GameObject(nameof(BoxSkinUnlockService)).AddComponent<BoxSkinUnlockService>();
            }
        }

        if (Includes(domains, PlayerDataDomain.Profile) && userProfileManager == null)
        {
            userProfileManager = new GameObject(nameof(UserProfileManager)).AddComponent<UserProfileManager>();
        }
    }

    async Task<PlayerDataOperationResult> ExecuteAsync(
        PlayerDataOperation operation,
        PlayerDataDomain domains,
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        if (domains == PlayerDataDomain.None)
        {
            return new PlayerDataOperationResult(operation, domains, true, 0);
        }

        try
        {
            await operationGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException exception)
        {
            return new PlayerDataOperationResult(operation, domains, false, 0, exception);
        }

        try
        {
            int maxAttempts = Mathf.Max(1, maxOperationAttempts);
            Exception lastException = null;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await action(cancellationToken);
                    return new PlayerDataOperationResult(operation, domains, true, attempt);
                }
                catch (OperationCanceledException exception)
                {
                    return new PlayerDataOperationResult(operation, domains, false, attempt, exception);
                }
                catch (Exception exception)
                {
                    lastException = exception;
                    if (attempt >= maxAttempts)
                    {
                        break;
                    }

                    if (retryDelaySeconds > 0f)
                    {
                        int delayMilliseconds = Mathf.CeilToInt(retryDelaySeconds * 1000f);
                        try
                        {
                            await Task.Delay(delayMilliseconds, cancellationToken);
                        }
                        catch (OperationCanceledException cancellationException)
                        {
                            return new PlayerDataOperationResult(
                                operation,
                                domains,
                                false,
                                attempt,
                                cancellationException);
                        }
                    }
                }
            }

            Debug.LogWarning(
                $"[PlayerDataCoordinator] {operation} failed after {maxAttempts} attempt(s). Domains: {domains}.\n{lastException}",
                this);
            return new PlayerDataOperationResult(operation, domains, false, maxAttempts, lastException);
        }
        finally
        {
            operationGate.Release();
        }
    }

    async Task LoadDomainsAsync(PlayerDataDomain domains, CancellationToken cancellationToken)
    {
        EnsureManagersFor(domains);

        // The entry gate already obtained and validated this snapshot before
        // Main was allowed to load. Do not first hydrate managers from their
        // Local*DataStores and then overwrite them: that makes an old device
        // JSON file an accidental source of truth for a SERVER_ONLY_V1 player.
        if (BackendSession.UsesServerOnlyStorage)
        {
            await LoadServerOnlyDomainsAsync(cancellationToken);
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            // A connected session uses manager memory as its live cache. Load
            // each local seed only when its manager has not loaded yet; later
            // UI refreshes must not replace runtime mutations with old files.
            await EnsureRuntimeCacheDomainsLoadedAsync(domains, cancellationToken);
            SynchronizeDerivedProgress(domains);
            return;
        }

        if (Includes(domains, PlayerDataDomain.Wallet) && currencyManager != null)
        {
            await currencyManager.LoadAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Heroes) && heroProgressManager != null)
        {
            await heroProgressManager.LoadAsync(heroManager != null ? heroManager.HeroDataSO : null, cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Runes) && runeManager != null)
        {
            await runeManager.LoadAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Skills) && skillProgressManager != null)
        {
            await skillProgressManager.LoadAsync(
                skillManager != null ? skillManager.GetSkillDefinitions() : null,
                cancellationToken);
            skillProgressManager.ApplyUnlockedMilestoneEffects(
                skillManager != null ? skillManager.GetSkillDefinitions() : null,
                skillManager);
        }

        if (Includes(domains, PlayerDataDomain.Stages) && stageProgressManager != null)
        {
            await stageProgressManager.EnsureLoadedAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Box) && boxProgressManager != null)
        {
            await boxProgressManager.LoadAsync(true, cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Profile) && userProfileManager != null)
        {
            await userProfileManager.LoadAsync(cancellationToken);
        }

        SynchronizeDerivedProgress(domains);

        // The remote economy slice needs all enabled migration sources loaded
        // before it can make a deliberate one-time decision. Partial UI reloads
        // must never trigger an implicit aggregate upload.
        bool hasEnabledSkillSources = !RemoteEconomyCoordinator.IsSkillProgressEnabledForCurrentBuild
            || Includes(domains, PlayerDataDomain.Skills);
        bool hasEnabledStageSources = !RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild
            || Includes(domains, PlayerDataDomain.Stages);
        if (RemoteEconomyCoordinator.IsEnabledForCurrentBuild
            && Includes(domains, PlayerDataDomain.Wallet)
            && Includes(domains, PlayerDataDomain.Heroes)
            && Includes(domains, PlayerDataDomain.Runes)
            && Includes(domains, PlayerDataDomain.Profile)
            && hasEnabledSkillSources
            && hasEnabledStageSources)
        {
            await RemoteEconomyCoordinator.GetOrCreate()
                .InitializeFromLoadedManagersAsync(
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
    }

    async Task EnsureRuntimeCacheDomainsLoadedAsync(
        PlayerDataDomain domains,
        CancellationToken cancellationToken)
    {
        if (Includes(domains, PlayerDataDomain.Wallet) && currencyManager != null)
        {
            await currencyManager.EnsureLoadedAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Heroes) && heroProgressManager != null)
        {
            await heroProgressManager.EnsureLoadedAsync(
                heroManager != null ? heroManager.HeroDataSO : null,
                cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Runes) && runeManager != null)
        {
            await runeManager.EnsureRuntimeCacheLoadedAsync(
                heroManager != null ? heroManager.HeroDataSO : null,
                cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Skills) && skillProgressManager != null)
        {
            await skillProgressManager.EnsureLoadedAsync(
                skillManager != null ? skillManager.GetSkillDefinitions() : null,
                cancellationToken);
            skillProgressManager.ApplyUnlockedMilestoneEffects(
                skillManager != null ? skillManager.GetSkillDefinitions() : null,
                skillManager);
        }

        if (Includes(domains, PlayerDataDomain.Stages) && stageProgressManager != null)
        {
            await stageProgressManager.EnsureLoadedAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Box) && boxProgressManager != null)
        {
            await boxProgressManager.EnsureLoadedFromDataStoreAsync(false, cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Profile) && userProfileManager != null)
        {
            await userProfileManager.EnsureLoadedAsync(cancellationToken);
        }
    }

    async Task SaveDomainsAsync(PlayerDataDomain domains, CancellationToken cancellationToken)
    {
        EnsureManagersFor(domains);

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            // Generic UI saves must never turn a runtime-cache mutation into
            // an individual local or server write. Only /save-all at a
            // configured event may persist connected-player state.
            if (!hasLoggedDeferredSnapshotSave)
            {
                hasLoggedDeferredSnapshotSave = true;
                Debug.LogWarning(
                    "[PlayerDataCoordinator] Kept the connected-player change in the runtime cache. " +
                    "A configured full-snapshot save event will persist it.",
                    this);
            }

            return;
        }

        if (SynchronizeDerivedProgress(domains))
        {
            domains |= PlayerDataDomain.Box;
        }

        if (Includes(domains, PlayerDataDomain.Wallet) && currencyManager != null)
        {
            await currencyManager.SaveAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Heroes) && heroProgressManager != null)
        {
            await heroProgressManager.SaveAsync(heroManager != null ? heroManager.HeroDataSO : null, cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Runes) && runeManager != null)
        {
            await runeManager.SaveAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Skills) && skillProgressManager != null)
        {
            await skillProgressManager.SaveAsync(
                skillManager != null ? skillManager.GetSkillDefinitions() : null,
                cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Stages) && stageProgressManager != null)
        {
            await stageProgressManager.SaveAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Box) && boxProgressManager != null)
        {
            await boxProgressManager.SaveAsync(cancellationToken);
        }

        if (Includes(domains, PlayerDataDomain.Profile) && userProfileManager != null)
        {
            await userProfileManager.SaveAsync(cancellationToken);
        }
    }

    bool SynchronizeDerivedProgress(PlayerDataDomain domains)
    {
        if (!Includes(domains, PlayerDataDomain.Box)
            && !Includes(domains, PlayerDataDomain.Stages))
        {
            return false;
        }

        return boxSkinUnlockService != null && boxSkinUnlockService.TryUnlockAvailableSkins();
    }

    async Task LoadServerOnlyDomainsAsync(CancellationToken cancellationToken)
    {
        RemoteEconomySnapshotResponse serverSnapshot = BackendSession.GetServerOnlyEconomySnapshotOrThrow();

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
                "SERVER_ONLY_V1 startup requires Currency, Hero, Rune, UserProfile, Skill, Stage, and Box managers " +
                "so the authoritative server snapshot can be projected before gameplay.");
        }

        await RemoteEconomyCoordinator.GetOrCreate()
            .InitializeFromServerBootstrapAsync(
                serverSnapshot,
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
        if (Application.isPlaying)
            await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
    }

    static bool Includes(PlayerDataDomain domains, PlayerDataDomain domain)
    {
        return (domains & domain) == domain;
    }

    void NotifyCompleted(Action<PlayerDataOperationResult> completed, PlayerDataOperationResult result)
    {
        if (completed == null)
        {
            return;
        }

        try
        {
            completed.Invoke(result);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }
    }
}
