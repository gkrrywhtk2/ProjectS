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
