using UnityEngine;

public class GameDataSaveManager : MonoBehaviour
{
    [SerializeField] private bool loadAllOnStart = true;
    [SerializeField] private PlayerDataCoordinator playerDataCoordinator;
    [SerializeField] private HeroHomeController heroHomeController;
    [SerializeField] private SkillPage skillPage;
    [SerializeField] private InGameBoxSkinApplier[] inGameBoxSkinAppliers;
    [SerializeField] private UserProfileUI userProfileUI;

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
        CacheReferences();
        playerDataCoordinator?.RequestLoad(PlayerDataDomain.All);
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
    }

    private void Start()
    {
        if (loadAllOnStart)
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
        if (result == null || !result.IsSuccess)
        {
            return;
        }

        heroHomeController?.RefreshHeroCards();
        RefreshInGameBoxSkins();
        skillPage?.Refresh();
        userProfileUI?.Refresh();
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
