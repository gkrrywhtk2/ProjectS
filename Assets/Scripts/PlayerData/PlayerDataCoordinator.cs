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
        if (domains == PlayerDataDomain.None)
        {
            return false;
        }

        PlayerDataCoordinator coordinator = FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include);
        if (coordinator == null)
        {
            return false;
        }

        coordinator.RequestSave(domains);
        return true;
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
        if (domains != PlayerDataDomain.None)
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
        currencyManager ??= FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        heroManager ??= FindFirstObjectByType<HeroManager>(FindObjectsInactive.Include);
        heroProgressManager ??= FindFirstObjectByType<HeroProgressManager>(FindObjectsInactive.Include);
        runeManager ??= FindFirstObjectByType<RuneManager>(FindObjectsInactive.Include);
        skillManager ??= FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        skillProgressManager ??= FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        boxProgressManager ??= FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        userProfileManager ??= FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        stageProgressManager ??= FindFirstObjectByType<StageProgressManager>(FindObjectsInactive.Include);
        boxSkinUnlockService ??= FindFirstObjectByType<BoxSkinUnlockService>(FindObjectsInactive.Include);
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

        // The remote economy slice needs all of its local migration sources
        // loaded before it can make a deliberate one-time decision. Partial
        // UI reloads must never trigger an implicit wallet/rune upload.
        if (RemoteEconomyCoordinator.IsEnabledForCurrentBuild
            && Includes(domains, PlayerDataDomain.Wallet)
            && Includes(domains, PlayerDataDomain.Heroes)
            && Includes(domains, PlayerDataDomain.Runes)
            && Includes(domains, PlayerDataDomain.Profile))
        {
            await RemoteEconomyCoordinator.GetOrCreate()
                .InitializeFromLoadedManagersAsync(
                    currencyManager,
                    heroManager,
                    heroProgressManager,
                    runeManager,
                    userProfileManager,
                    cancellationToken);
        }
    }

    async Task SaveDomainsAsync(PlayerDataDomain domains, CancellationToken cancellationToken)
    {
        EnsureManagersFor(domains);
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
