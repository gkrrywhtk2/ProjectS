using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class HeroProgressManager : MonoBehaviour
{
    IHeroProgressDataStore dataStore;
    HeroProgressService progressService;
    bool isLoaded;

    public bool HasUnsavedChanges => progressService != null && progressService.HasUnsavedChanges;

    void Awake()
    {
        EnsureService();
    }

    public UserHeroCollectionData EnsureLoaded(IEnumerable<HeroData> heroDataCollection)
    {
        EnsureService();

        if (!isLoaded)
        {
            UserHeroCollectionData loadedData = progressService.Load(heroDataCollection);
            isLoaded = true;
            return loadedData;
        }

        return progressService.LoadAndInitialize(heroDataCollection);
    }

    public async Task<UserHeroCollectionData> EnsureLoadedAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        EnsureService();

        if (!isLoaded)
        {
            UserHeroCollectionData loadedData = await progressService.LoadAsync(heroDataCollection, cancellationToken);
            isLoaded = true;
            return loadedData;
        }

        return progressService.LoadAndInitialize(heroDataCollection);
    }

    public UserHeroCollectionData Load(IEnumerable<HeroData> heroDataCollection)
    {
        EnsureService();
        UserHeroCollectionData data = progressService.Load(heroDataCollection);
        isLoaded = true;
        return data;
    }

    public async Task<UserHeroCollectionData> LoadAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        EnsureService();
        UserHeroCollectionData data = await progressService.LoadAsync(heroDataCollection, cancellationToken);
        isLoaded = true;
        return data;
    }

    public void Save(IEnumerable<HeroData> heroDataCollection)
    {
        EnsureLoaded(heroDataCollection);
        progressService.Save();
    }

    public async Task SaveAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(heroDataCollection, cancellationToken);
        await progressService.SaveAsync(cancellationToken);
    }

    public HeroProgressData GetProgress(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.GetProgress(heroDataCollection, heroId);
    }

    public bool TryAddExp(IEnumerable<HeroData> heroDataCollection, string heroId, int amount)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.TryAddExp(heroDataCollection, heroId, amount);
    }

    public bool TryUpgrade(IEnumerable<HeroData> heroDataCollection, string heroId, int maxExp, int maxLevel)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.TryUpgrade(heroDataCollection, heroId, maxExp, maxLevel);
    }

    public bool TrySetOwned(IEnumerable<HeroData> heroDataCollection, string heroId, bool isOwned)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.TrySetOwned(heroDataCollection, heroId, isOwned);
    }

    public bool TryEquip(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.TryEquip(heroDataCollection, heroId);
    }

    public bool TryUnequip(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        EnsureLoaded(heroDataCollection);
        return progressService.TryUnequip(heroDataCollection, heroId);
    }

    public void SetDataStore(IHeroProgressDataStore nextDataStore)
    {
        dataStore = nextDataStore ?? new LocalHeroProgressDataStore();
        progressService = new HeroProgressService(dataStore);
        isLoaded = false;
    }

    void EnsureService()
    {
        dataStore ??= new LocalHeroProgressDataStore();
        progressService ??= new HeroProgressService(dataStore);
    }
}
