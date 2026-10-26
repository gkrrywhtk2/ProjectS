using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class GameDataSaveManager : MonoBehaviour
{
    [SerializeField] private bool loadAllOnStart = true;
    [SerializeField] private PlayerDataCoordinator playerDataCoordinator;
    [SerializeField] private HeroHomeController heroHomeController;
    [SerializeField] private SkillPage skillPage;
    [SerializeField] private InGameBoxSkinApplier[] inGameBoxSkinAppliers;
    [SerializeField] private UserProfileUI userProfileUI;

    readonly TaskCompletionSource<PlayerDataOperationResult> initializationCompletion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly CancellationTokenSource lifetimeCancellation = new();
    bool initializationRequested;

    /// <summary>
    /// Completes after the first full data load and its UI refresh. When automatic
    /// loading is disabled, the first manually requested full load completes it.
    /// </summary>
    public Task<PlayerDataOperationResult> InitializationTask => initializationCompletion.Task;

    public void Save()
    {
        SaveAll();
    }

    public void Load()
    {
        LoadAll();
    }

    public void SaveAll()
    {
        CacheReferences();
        playerDataCoordinator?.RequestSave(PlayerDataDomain.All);
    }

    public void LoadAll()
    {
        initializationRequested = true;
        _ = LoadAllAsync();
    }

    async Task LoadAllAsync()
    {
        try
        {
            CacheReferences();
            SubscribeToPersistenceEvents();
            PlayerDataOperationResult result = await playerDataCoordinator.LoadAsync(
                PlayerDataDomain.All, lifetimeCancellation.Token);

            // Normally the coordinator's event already refreshed the UI. If an
            // earlier subscriber threw, it may have interrupted event delivery.
            if (!InitializationTask.IsCompleted)
                HandleLoadCompleted(result);
        }
        catch (OperationCanceledException) when (lifetimeCancellation.IsCancellationRequested)
        {
            initializationCompletion.TrySetCanceled();
        }
        catch (Exception exception)
        {
            initializationCompletion.TrySetResult(new PlayerDataOperationResult(
                PlayerDataOperation.Load, PlayerDataDomain.All, false, 0, exception));
            Debug.LogException(exception, this);
        }
    }

    private void Reset()
    {
        CacheReferences();
    }

    private void Awake()
    {
        CacheReferences();
        SubscribeToPersistenceEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeFromPersistenceEvents();
        initializationCompletion.TrySetCanceled();
        lifetimeCancellation.Cancel();
        lifetimeCancellation.Dispose();
    }

    private void Start()
    {
        if (loadAllOnStart && !initializationRequested && !InitializationTask.IsCompleted)
        {
            LoadAll();
        }
    }

    private void CacheReferences()
    {
        if (playerDataCoordinator == null)
        {
            playerDataCoordinator = FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include);
        }

        if (playerDataCoordinator == null)
        {
            playerDataCoordinator = PlayerDataCoordinator.GetOrCreate();
        }

        if (heroHomeController == null)
        {
            heroHomeController = FindFirstObjectByType<HeroHomeController>(FindObjectsInactive.Include);
        }

        if (skillPage == null)
        {
            skillPage = FindFirstObjectByType<SkillPage>(FindObjectsInactive.Include);
        }

        if (userProfileUI == null)
        {
            userProfileUI = FindFirstObjectByType<UserProfileUI>(FindObjectsInactive.Include);
        }

        if (inGameBoxSkinAppliers == null || inGameBoxSkinAppliers.Length == 0)
        {
            inGameBoxSkinAppliers = FindObjectsByType<InGameBoxSkinApplier>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
        }
    }

    private void SubscribeToPersistenceEvents()
    {
        if (playerDataCoordinator == null)
        {
            return;
        }

        playerDataCoordinator.LoadCompleted -= HandleLoadCompleted;
        playerDataCoordinator.LoadCompleted += HandleLoadCompleted;
        playerDataCoordinator.SaveCompleted -= HandleSaveCompleted;
        playerDataCoordinator.SaveCompleted += HandleSaveCompleted;
    }

    private void UnsubscribeFromPersistenceEvents()
    {
        if (playerDataCoordinator == null)
        {
            return;
        }

        playerDataCoordinator.LoadCompleted -= HandleLoadCompleted;
        playerDataCoordinator.SaveCompleted -= HandleSaveCompleted;
    }

    private void HandleLoadCompleted(PlayerDataOperationResult result)
    {
        if (result == null)
        {
            return;
        }

        bool isFullLoad = result.Operation == PlayerDataOperation.Load
            && (result.Domains & PlayerDataDomain.All) == PlayerDataDomain.All;
        if (!result.IsSuccess)
        {
            if (isFullLoad)
                initializationCompletion.TrySetResult(result);
            return;
        }

        try
        {
            heroHomeController?.RefreshHeroCards();
            RefreshInGameBoxSkins();
            skillPage?.Refresh();
            userProfileUI?.Refresh();
        }
        catch (Exception exception)
        {
            if (isFullLoad)
            {
                initializationCompletion.TrySetResult(new PlayerDataOperationResult(
                    result.Operation, result.Domains, false, result.AttemptCount, exception));
            }
            throw;
        }

        if (isFullLoad)
            initializationCompletion.TrySetResult(result);
    }

    private void HandleSaveCompleted(PlayerDataOperationResult result)
    {
        if (result == null || !result.IsSuccess)
        {
            return;
        }

        RefreshInGameBoxSkins();
        userProfileUI?.Refresh();
    }

    private void RefreshInGameBoxSkins()
    {
        if (inGameBoxSkinAppliers == null || inGameBoxSkinAppliers.Length == 0)
        {
            inGameBoxSkinAppliers = FindObjectsByType<InGameBoxSkinApplier>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
        }

        if (inGameBoxSkinAppliers == null)
        {
            return;
        }

        foreach (InGameBoxSkinApplier applier in inGameBoxSkinAppliers)
        {
            applier?.Refresh();
        }
    }
}
