using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class HeroProgressService
{
    // Matches the server's stored hero EXP limit, including fragments for unowned heroes.
    public const int MaxStoredExp = 1_000_000;
    readonly IHeroProgressDataStore dataStore;
    UserHeroCollectionData cachedData;
    bool hasUnsavedChanges;

    public bool HasUnsavedChanges => hasUnsavedChanges;
    public UserHeroCollectionData CurrentData => cachedData;

    public HeroProgressService(IHeroProgressDataStore dataStore)
    {
        this.dataStore = dataStore;
    }

    public UserHeroCollectionData LoadAndInitialize(IEnumerable<HeroData> heroDataCollection)
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (BackendSession.UsesServerOnlyStorage)
        {
            return cachedData;
        }

        UserHeroCollectionData data = GetOrLoadData();
        bool isFreshCollection = IsFreshCollection(data);
        bool hasChanged = EnsureHeroProgressEntries(data, heroDataCollection);
        if (isFreshCollection && !BackendSession.UsesServerOnlyStorage)
        {
            hasChanged |= ApplyNewPlayerBaseline(data);
        }
        hasChanged |= EnsureSelectedHeroIsValid(data);

        if (hasChanged)
        {
            MarkDirty();
        }

        return data;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (cachedData == null)
        {
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        if (dataStore != null)
        {
            await dataStore.SaveAsync(cachedData, cancellationToken);
        }

        hasUnsavedChanges = false;
    }

    public UserHeroCollectionData Load(IEnumerable<HeroData> heroDataCollection)
    {
        return LoadAsync(heroDataCollection).GetAwaiter().GetResult();
    }

    public async Task<UserHeroCollectionData> LoadAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (BackendSession.UsesServerOnlyStorage)
        {
            return cachedData;
        }

        cachedData = dataStore != null
            ? await dataStore.LoadAsync(cancellationToken)
            : new UserHeroCollectionData();

        bool isFreshCollection = IsFreshCollection(cachedData);
        bool hasChanged = EnsureHeroProgressEntries(cachedData, heroDataCollection);
        if (isFreshCollection && !BackendSession.UsesServerOnlyStorage)
        {
            hasChanged |= ApplyNewPlayerBaseline(cachedData);
        }
        hasChanged |= EnsureSelectedHeroIsValid(cachedData);
        hasUnsavedChanges = hasChanged;
        return cachedData;
    }

    /// <summary>
    /// Replaces the live projection only with a snapshot already accepted by
    /// the server; arbitrary caller data never becomes authority.
    /// </summary>
    public void ApplyAuthoritative(
        UserHeroCollectionData authoritativeData,
        IEnumerable<HeroData> heroDataCollection)
    {
        cachedData = authoritativeData ?? new UserHeroCollectionData();

        // SERVER_ONLY_V1 must use the server's complete Hero aggregate as-is.
        // Creating missing entries or choosing a fallback hero here would make
        // the client manufacture an initial state after the handshake.
        if (!BackendSession.UsesServerOnlyStorage)
        {
            EnsureHeroProgressEntries(cachedData, heroDataCollection);
            EnsureSelectedHeroIsValid(cachedData);
        }

        hasUnsavedChanges = !BackendSession.UsesServerOnlyStorage;
    }

    public bool TryAddExp(IEnumerable<HeroData> heroDataCollection, string heroId, int amount)
    {
        if (string.IsNullOrWhiteSpace(heroId) || amount <= 0)
        {
            return false;
        }

        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        HeroProgressData progressData = FindHeroProgress(data, heroId);
        if (progressData == null || progressData.exp < 0
            || (long)progressData.exp + amount > MaxStoredExp)
        {
            return false;
        }

        progressData.exp += amount;
        MarkDirty();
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
        MarkDirty();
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

        MarkDirty();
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
        MarkDirty();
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
        MarkDirty();
        return true;
    }

    public HeroProgressData GetProgress(IEnumerable<HeroData> heroDataCollection, string heroId)
    {
        UserHeroCollectionData data = LoadAndInitialize(heroDataCollection);
        return FindHeroProgress(data, heroId);
    }

    UserHeroCollectionData GetOrLoadData()
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (cachedData == null)
        {
            cachedData = dataStore != null
                ? dataStore.LoadBlocking()
                : new UserHeroCollectionData();
        }

        return cachedData;
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
    }

    static bool IsFreshCollection(UserHeroCollectionData data)
    {
        return data == null || data.heroes == null || data.heroes.Count == 0;
    }

    static bool ApplyNewPlayerBaseline(UserHeroCollectionData data)
    {
        if (NewPlayerBaselineV2.ApplyFreshHeroCollection(data))
        {
            return true;
        }

        Debug.LogError(
            $"[HeroProgressService] NewPlayerBaselineV{NewPlayerBaselineV2.Version} requires " +
            $"'{NewPlayerBaselineV2.DefaultSelectedHeroId}' in the loaded hero catalog.");
        return false;
    }

    void ThrowIfServerOnlySnapshotWasNotApplied()
    {
        if (BackendSession.UsesServerOnlyStorage && cachedData == null)
        {
            throw new System.InvalidOperationException(
                "SERVER_ONLY_V1 hero progress must be initialized from the startup economy snapshot.");
        }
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

    bool EnsureSelectedHeroIsValid(UserHeroCollectionData data)
    {
        if (data == null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(data.selectedHeroId))
        {
            if (data.selectedHeroId == string.Empty)
            {
                return false;
            }

            data.selectedHeroId = string.Empty;
            return true;
        }

        HeroProgressData selectedHeroProgress = FindHeroProgress(data, data.selectedHeroId);
        if (selectedHeroProgress != null && selectedHeroProgress.isOwned)
        {
            return false;
        }

        data.selectedHeroId = string.Empty;
        return true;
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
