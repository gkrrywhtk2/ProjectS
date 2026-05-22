using System.Collections.Generic;
using UnityEngine;

public class HeroProgressService
{
    readonly IHeroProgressDataStore dataStore;

    public HeroProgressService(IHeroProgressDataStore dataStore)
    {
        this.dataStore = dataStore;
    }

    public UserHeroCollectionData LoadAndInitialize(IEnumerable<HeroData> heroDataCollection)
    {
        UserHeroCollectionData data = dataStore != null
            ? dataStore.Load()
            : new UserHeroCollectionData();

        if (EnsureHeroProgressEntries(data, heroDataCollection) && dataStore != null)
        {
            dataStore.Save(data);
        }

        return data;
    }

    public bool TryAddExp(IEnumerable<HeroData> heroDataCollection, string heroId, int amount)
    {
        if (string.IsNullOrWhiteSpace(heroId) || amount <= 0)
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        HeroProgressData progressData = FindHeroProgress(data, heroId);
        if (progressData == null)
        {
            return false;
        }

        progressData.exp = Mathf.Max(0, progressData.exp + amount);
        Save(data);
        return true;
    }

    public bool TryUpgrade(IEnumerable<HeroData> heroDataCollection, string heroId, int maxExp, int maxLevel)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        HeroProgressData progressData = FindHeroProgress(data, heroId);
        if (progressData == null)
        {
            return false;
        }

        int safeMaxLevel = Mathf.Max(1, maxLevel);
        int safeMaxExp = Mathf.Max(1, maxExp);
        if (progressData.level >= safeMaxLevel || progressData.exp < safeMaxExp)
        {
            return false;
        }

        progressData.level = Mathf.Min(progressData.level + 1, safeMaxLevel);
        progressData.exp = Mathf.Max(0, progressData.exp - safeMaxExp);
        Save(data);
        return true;
    }

    public bool TrySetOwned(IEnumerable<HeroData> heroDataCollection, string heroId, bool isOwned)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        HeroProgressData progressData = FindHeroProgress(data, heroId);
        if (progressData == null)
        {
            return false;
        }

        progressData.isOwned = isOwned;

        if (!isOwned && string.Equals(data.selectedHeroId, heroId, System.StringComparison.Ordinal))
        {
            data.selectedHeroId = string.Empty;
        }

        Save(data);
        return true;
    }

    public bool TryEquip(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        HeroProgressData progressData = FindHeroProgress(data, heroId);
        if (progressData == null || !progressData.isOwned)
        {
            return false;
        }

        data.selectedHeroId = heroId;
        Save(data);
        return true;
    }

    public bool TryUnequip(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        if (!string.Equals(data.selectedHeroId, heroId, System.StringComparison.Ordinal))
        {
            return false;
        }

        data.selectedHeroId = string.Empty;
        Save(data);
        return true;
    }

    public HeroProgressData GetProgress(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        return FindHeroProgress(data, heroId);
    }

    void Save(UserHeroCollectionData data)
    {
        dataStore?.Save(data);
    }

    bool EnsureHeroProgressEntries(UserHeroCollectionData data, IEnumerable<HeroData> heroDataCollection)
    {
        if (data == null || heroDataCollection == null)
        {
            return false;
        }

        if (data.heroes == null)
        {
            data.heroes = new();
        }

        HashSet<string> existingHeroIds = new();
        foreach (HeroProgressData heroProgressData in data.heroes)
        {
            if (heroProgressData == null || string.IsNullOrWhiteSpace(heroProgressData.heroId))
            {
                continue;
            }

            existingHeroIds.Add(heroProgressData.heroId);
        }

        bool hasChanged = false;
        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(heroData.HeroId))
            {
                Debug.LogWarning($"[HeroProgressService] HeroData has an empty heroId. Asset: {heroData.name}");
                continue;
            }

            if (existingHeroIds.Contains(heroData.HeroId))
            {
                continue;
            }

            data.heroes.Add(CreateDefaultProgressData(heroData.HeroId));
            existingHeroIds.Add(heroData.HeroId);
            hasChanged = true;
        }

        return hasChanged;
    }

    static HeroProgressData FindHeroProgress(UserHeroCollectionData data, string heroId)
    {
        if (data == null || data.heroes == null || string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        foreach (HeroProgressData heroProgressData in data.heroes)
        {
            if (heroProgressData == null)
            {
                continue;
            }

            if (string.Equals(heroProgressData.heroId, heroId, System.StringComparison.Ordinal))
            {
                return heroProgressData;
            }
        }

        return null;
    }

    static HeroProgressData CreateDefaultProgressData(string heroId)
    {
        return new HeroProgressData
        {
            heroId = heroId,
            isOwned = false,
            level = 1,
            exp = 0
        };
    }
}
