using System.Collections.Generic;
using UnityEngine;

public class HeroHomeController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroHome_HeroCard heroCardPrefab;
    [SerializeField] private Transform heroCardRoot;

    [Header("Progression")]
    [SerializeField, Min(1)] private int maxHeroLevel = 10;
    [SerializeField, Min(1)] private int expPerLevel = 100;

    readonly List<HeroHome_HeroCard> spawnedCards = new();
    IHeroProgressDataStore dataStore;
    HeroProgressService progressService;

    private void Awake()
    {
        CacheReferences();
        dataStore = new LocalHeroProgressDataStore();
        progressService = new HeroProgressService(dataStore);
    }

    private void OnEnable()
    {
        RefreshHeroCards();
    }

    public void Open()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            return;
        }

        RefreshHeroCards();
    }

    public void RefreshHeroCards()
    {
        CacheReferences();
        EnsureProgressService();
        ClearHeroCards();

        if (heroManager == null || heroCardPrefab == null || heroCardRoot == null)
        {
            Debug.LogWarning("[HeroHomeController] Missing reference for hero card generation.", this);
            return;
        }

        HeroData[] heroDataCollection = heroManager.HeroDataSO;
        if (heroDataCollection == null)
        {
            return;
        }

        UserHeroCollectionData userHeroCollectionData = progressService.LoadAndInitialize(heroDataCollection);

        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            progressByHeroId.TryGetValue(heroData.HeroId, out HeroProgressData progressData);

            HeroHome_HeroCard card = Instantiate(heroCardPrefab, heroCardRoot);
            card.Init(heroData, progressData, GetMaxExp(progressData), maxHeroLevel);
            spawnedCards.Add(card);
        }
    }

    private void ClearHeroCards()
    {
        foreach (HeroHome_HeroCard card in spawnedCards)
        {
            if (card != null)
            {
                Destroy(card.gameObject);
            }
        }

        spawnedCards.Clear();
    }

    private Dictionary<string, HeroProgressData> BuildProgressLookup(UserHeroCollectionData data)
    {
        Dictionary<string, HeroProgressData> lookup = new();

        if (data == null || data.heroes == null)
        {
            return lookup;
        }

        foreach (HeroProgressData heroProgressData in data.heroes)
        {
            if (heroProgressData == null || string.IsNullOrWhiteSpace(heroProgressData.heroId))
            {
                continue;
            }

            lookup[heroProgressData.heroId] = heroProgressData;
        }

        return lookup;
    }

    private int GetMaxExp(HeroProgressData progressData)
    {
        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        return Mathf.Max(1, level * expPerLevel);
    }

    private void CacheReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }
    }

    private void EnsureProgressService()
    {
        if (dataStore == null)
        {
            dataStore = new LocalHeroProgressDataStore();
        }

        if (progressService == null)
        {
            progressService = new HeroProgressService(dataStore);
        }
    }
}
