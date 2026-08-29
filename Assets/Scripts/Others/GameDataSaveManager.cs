using UnityEngine;

public class GameDataSaveManager : MonoBehaviour
{
    [SerializeField] private bool loadAllOnStart = true;
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private HeroHomeController heroHomeController;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private SkillPage skillPage;
    [SerializeField] private BoxProgressManager boxProgressManager;
    [SerializeField] private BoxSkinUnlockService boxSkinUnlockService;
    [SerializeField] private InGameBoxSkinApplier[] inGameBoxSkinAppliers;
    [SerializeField] private UserProfileManager userProfileManager;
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
        currencyManager?.Save();
        heroProgressManager?.Save(heroManager != null ? heroManager.HeroDataSO : null);
        runeManager?.Save();
        skillProgressManager?.Save(skillManager != null ? skillManager.GetSkillDefinitions() : null);
        boxSkinUnlockService?.TryUnlockAvailableSkins();
        boxProgressManager?.Save();
        userProfileManager?.Save();
        RefreshInGameBoxSkins();
        userProfileUI?.Refresh();
    }

    public void LoadAll()
    {
        CacheReferences();
        currencyManager?.Load();
        heroProgressManager?.Load(heroManager != null ? heroManager.HeroDataSO : null);
        heroHomeController?.RefreshHeroCards();
        runeManager?.Load();
        skillProgressManager?.Load(skillManager != null ? skillManager.GetSkillDefinitions() : null);
        skillProgressManager?.ApplyUnlockedMilestoneEffects(
            skillManager != null ? skillManager.GetSkillDefinitions() : null,
            skillManager);
        boxProgressManager?.Load();
        userProfileManager?.Load();
        boxSkinUnlockService?.TryUnlockAvailableSkins();
        RefreshInGameBoxSkins();
        skillPage?.Refresh();
        userProfileUI?.Refresh();
    }

    private void Reset()
    {
        CacheReferences();
    }

    private void Awake()
    {
        CacheReferences();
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
        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (heroHomeController == null)
        {
            heroHomeController = FindFirstObjectByType<HeroHomeController>();
        }

        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        if (heroProgressManager == null)
        {
            heroProgressManager = FindFirstObjectByType<HeroProgressManager>();
        }

        if (heroProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(HeroProgressManager));
            heroProgressManager = managerObject.AddComponent<HeroProgressManager>();
        }

        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }

        if (skillManager == null)
        {
            skillManager = FindFirstObjectByType<SkillManager>();
        }

        if (skillProgressManager == null)
        {
            skillProgressManager = FindFirstObjectByType<SkillProgressManager>();
        }

        if (skillProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(SkillProgressManager));
            skillProgressManager = managerObject.AddComponent<SkillProgressManager>();
        }

        if (skillPage == null)
        {
            skillPage = FindFirstObjectByType<SkillPage>();
        }

        if (boxProgressManager == null)
        {
            boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        }

        if (boxProgressManager == null)
        {
            GameObject managerObject = new GameObject(nameof(BoxProgressManager));
            boxProgressManager = managerObject.AddComponent<BoxProgressManager>();
        }

        if (boxSkinUnlockService == null)
        {
            boxSkinUnlockService = FindFirstObjectByType<BoxSkinUnlockService>(FindObjectsInactive.Include);
        }

        if (boxSkinUnlockService == null)
        {
            GameObject serviceObject = new GameObject(nameof(BoxSkinUnlockService));
            boxSkinUnlockService = serviceObject.AddComponent<BoxSkinUnlockService>();
        }

        if (userProfileManager == null)
        {
            userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        }

        if (userProfileManager == null)
        {
            GameObject managerObject = new GameObject(nameof(UserProfileManager));
            userProfileManager = managerObject.AddComponent<UserProfileManager>();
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
