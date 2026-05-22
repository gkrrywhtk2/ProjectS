using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class HeroHomeController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HeroManager heroManager;
    [SerializeField] private HeroHome_HeroCard heroCardPrefab;
    [SerializeField] private Transform heroCardRoot;

    [Header("Progression")]
    [SerializeField, Min(1)] private int maxHeroLevel = 10;
    [SerializeField, Min(1)] private int expPerLevel = 100;
    [SerializeField, Min(1)] private int debugExpAmount = 10;

    readonly List<HeroHome_HeroCard> spawnedCards = new();
    IHeroProgressDataStore dataStore;
    HeroProgressService progressService;
    [SerializeField, FormerlySerializedAs("HeroDetail_UI")] private GameObject heroDetailRoot;
    [SerializeField] private HeroDetail heroDetail;

    private void Awake()
    {
        CacheReferences();
        dataStore = new LocalHeroProgressDataStore();
        progressService = new HeroProgressService(dataStore);
    }

    public void Open()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    // Button entry point: load hero progress data and rebuild the hero cards.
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
            card.Init(heroData, progressData, GetMaxExp(progressData), maxHeroLevel, OpenHeroDetail);
            spawnedCards.Add(card);
        }
    }

    public void OpenHeroDetail(string heroId)
    {
        if (!TryCreateHeroDetailViewData(heroId, out HeroDetailViewData viewData))
        {
            return;
        }

        CacheHeroDetail();
        if (heroDetail == null)
        {
            Debug.LogWarning("[HeroHomeController] HeroDetail reference is missing.", this);
            return;
        }

        if (heroDetailRoot != null && !heroDetailRoot.activeSelf)
        {
            heroDetailRoot.SetActive(true);
        }

        heroDetail.Open(viewData);
    }

    public void AddHeroExp(string heroId)
    {
        AddHeroExp(heroId, debugExpAmount);
    }

    public void AddHeroExp(string heroId, int amount)
    {
        if (TryAddHeroExp(heroId, amount))
        {
            RefreshHeroCards();
        }
    }

    public bool TryAddHeroExp(string heroId, int amount)
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroProgressData progressData = progressService.GetProgress(heroDataCollection, heroId);
        if (progressData == null || progressData.level >= maxHeroLevel)
        {
            return false;
        }

        return progressService.TryAddExp(heroDataCollection, heroId, amount);
    }

    public void UpgradeHero(string heroId)
    {
        if (TryUpgradeHero(heroId))
        {
            RefreshHeroCards();
        }
    }

    public bool TryUpgradeHero(string heroId)
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroProgressData progressData = progressService.GetProgress(heroDataCollection, heroId);
        int maxExp = GetMaxExp(progressData);
        return progressService.TryUpgrade(heroDataCollection, heroId, maxExp, maxHeroLevel);
    }

    public void SetHeroOwned(string heroId, bool isOwned)
    {
        if (TrySetHeroOwned(heroId, isOwned))
        {
            RefreshHeroCards();
        }
    }

    public void UnlockHero(string heroId)
    {
        SetHeroOwned(heroId, true);
    }

    public void LockHero(string heroId)
    {
        SetHeroOwned(heroId, false);
    }

    public bool TrySetHeroOwned(string heroId, bool isOwned)
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        return progressService.TrySetOwned(heroDataCollection, heroId, isOwned);
    }

    public void EquipHero(string heroId)
    {
        if (TryEquipHero(heroId))
        {
            RefreshHeroCards();
        }
    }

    public bool TryEquipHero(string heroId)
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        bool isEquipped = progressService.TryEquip(heroDataCollection, heroId);
        if (isEquipped)
        {
            ApplyEquippedHeroToManager(heroId, heroDataCollection);
        }

        return isEquipped;
    }

    public void UnequipHero(string heroId)
    {
        if (TryUnequipHero(heroId))
        {
            RefreshHeroCards();
        }
    }

    public bool TryUnequipHero(string heroId)
    {
        if (!TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        return progressService.TryUnequip(heroDataCollection, heroId);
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

    private bool TryGetHeroDataCollection(out HeroData[] heroDataCollection)
    {
        CacheReferences();
        EnsureProgressService();

        heroDataCollection = heroManager != null ? heroManager.HeroDataSO : null;
        return heroDataCollection != null;
    }

    private void ApplyEquippedHeroToManager(string heroId, HeroData[] heroDataCollection)
    {
        if (heroManager == null || heroDataCollection == null)
        {
            return;
        }

        for (int i = 0; i < heroDataCollection.Length; i++)
        {
            HeroData heroData = heroDataCollection[i];
            if (heroData == null || !string.Equals(heroData.HeroId, heroId, System.StringComparison.Ordinal))
            {
                continue;
            }

            heroManager.SetSelectedHeroIndex(i);
            return;
        }
    }

    private bool TryCreateHeroDetailViewData(string heroId, out HeroDetailViewData viewData)
    {
        viewData = null;

        if (string.IsNullOrWhiteSpace(heroId) || !TryGetHeroDataCollection(out HeroData[] heroDataCollection))
        {
            return false;
        }

        HeroData heroData = FindHeroData(heroDataCollection, heroId);
        if (heroData == null)
        {
            return false;
        }

        UserHeroCollectionData userHeroCollectionData = progressService.LoadAndInitialize(heroDataCollection);
        Dictionary<string, HeroProgressData> progressByHeroId = BuildProgressLookup(userHeroCollectionData);
        progressByHeroId.TryGetValue(heroId, out HeroProgressData progressData);

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        int exp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        int maxExp = Mathf.Max(1, level * expPerLevel);
        bool isMaxLevel = level >= maxHeroLevel;
        bool isUpgradeReady = !isMaxLevel && exp >= maxExp;

        viewData = new HeroDetailViewData
        {
            heroId = heroData.HeroId,
            displayName = string.IsNullOrWhiteSpace(heroData.HeroId) ? heroData.name : heroData.HeroId,
            characterImage = heroData.CardImage,
            isOwned = progressData != null && progressData.isOwned,
            isEquipped = userHeroCollectionData != null && string.Equals(userHeroCollectionData.selectedHeroId, heroId, System.StringComparison.Ordinal),
            isUpgradeReady = isUpgradeReady,
            isMaxLevel = isMaxLevel,
            level = level,
            exp = exp,
            maxExp = maxExp,
            maxLevel = maxHeroLevel,
            progress = isMaxLevel ? 1f : Mathf.Clamp01((float)exp / maxExp),
            progressText = GetProgressText(exp, maxExp, isMaxLevel, isUpgradeReady),
            rankIndex = 0,
            badgeIconIndex = isMaxLevel ? 1 : 0,
            baseAttackPower = heroData.BaseAttackPower,
            attackSpeed = heroData.AttackSpeed,
            criticalChance = heroData.CriticalChance,
            criticalDamage = heroData.CriticalDamage
        };

        return true;
    }

    private static HeroData FindHeroData(HeroData[] heroDataCollection, string heroId)
    {
        if (heroDataCollection == null || string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            if (string.Equals(heroData.HeroId, heroId, System.StringComparison.Ordinal))
            {
                return heroData;
            }
        }

        return null;
    }

    private static string GetProgressText(int exp, int maxExp, bool isMaxLevel, bool isUpgradeReady)
    {
        if (isMaxLevel)
        {
            return "MAX";
        }

        return isUpgradeReady ? "Upgrade" : $"{exp}/{maxExp}";
    }

    private void CacheHeroDetail()
    {
        if (heroDetail != null)
        {
            return;
        }

        if (heroDetailRoot != null)
        {
            heroDetail = heroDetailRoot.GetComponentInChildren<HeroDetail>(true);
        }

        if (heroDetail != null)
        {
            return;
        }

        HeroDetail[] heroDetails = Resources.FindObjectsOfTypeAll<HeroDetail>();
        foreach (HeroDetail target in heroDetails)
        {
            if (target != null && target.gameObject.scene.IsValid())
            {
                heroDetail = target;
                return;
            }
        }
    }

    private void CacheReferences()
    {
        if (heroManager == null)
        {
            heroManager = FindFirstObjectByType<HeroManager>();
        }

        CacheHeroDetail();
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
