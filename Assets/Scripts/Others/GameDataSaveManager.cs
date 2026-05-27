using UnityEngine;

public class GameDataSaveManager : MonoBehaviour
{
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private HeroHomeController heroHomeController;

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
        heroHomeController?.Save();
    }

    public void LoadAll()
    {
        CacheReferences();
        currencyManager?.Load();
        heroHomeController?.Load();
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
    }
}
