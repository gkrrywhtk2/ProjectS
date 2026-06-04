using UnityEngine;

public class GameDataSaveManager : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private HeroHomeController heroHomeController;
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroProgressManager heroProgressManager;
    [SerializeField] private RuneManager runeManager;
    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private SkillPage skillPage;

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
        skillPage?.Refresh();
    }

    private void Reset()
    {
        CacheReferences();
    }

    private void Awake()
    {
        CacheReferences();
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
    }
}
