using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class BoxProgressManager : MonoBehaviour
{
    public const int MinLevel = 1;
    public const int MaxLevel = 30;
    public const int BaseMaxHealth = 3000;
    public const int MaxHealthIncreasePerLevel = 100;
    public const int MaxLevelMaxHealth = 6000;
    public const int BaseUpgradeCost = 1000;
    public const int UpgradeCostIncreasePerLevel = 100;

    [SerializeField] private Box_Health boxHealth;
    [SerializeField] private BoxSkinManager boxSkinManager;
    [SerializeField] private bool applyProgressToBoxHealthOnAwake = true;

    IBoxProgressDataStore dataStore;
    BoxProgressData cachedData;
    bool hasUnsavedChanges;
    bool hasLoadedFromDataStore;

    public event Action<BoxProgressManager> ProgressChanged;

    public int Level => EnsureProgressData().level;
    public int MaxHealth => GetMaxHealthForLevel(Level);
    public int NextUpgradeCost => GetUpgradeCostForLevel(Level);
    public bool IsMaxLevel => Level >= MaxLevel;
    public bool HasUnsavedChanges => hasUnsavedChanges;
    public bool HasLoadedFromDataStore => hasLoadedFromDataStore;
    public string SelectedSkinId
    {
        get
        {
            return EnsureProgressData().selectedSkinId;
        }
    }

    private void Awake()
    {
        EnsureService();

        // A SERVER_ONLY_V1 session gets its state from the completed startup
        // handshake. Do not manufacture a local Box default before that
        // projection arrives.
        if (!UsesRemoteAuthoritativeStorage)
        {
            EnsureRuntimeData();
        }

        if (applyProgressToBoxHealthOnAwake)
        {
            ApplyToBoxHealth(true);
        }
    }

    public BoxProgressData Load()
    {
        return Load(true);
    }

    public BoxProgressData Load(bool fillHealth)
    {
        return LoadAsync(fillHealth).GetAwaiter().GetResult();
    }

    public async Task<BoxProgressData> LoadAsync(
        bool fillHealth = true,
        CancellationToken cancellationToken = default)
    {
        EnsureService();

        if (UsesRemoteAuthoritativeStorage)
        {
            EnsureAuthoritativeRuntimeData();
            ApplyToBoxHealth(fillHealth);
            return cachedData;
        }

        BoxProgressData data = await dataStore.LoadAsync(cancellationToken);
        SetRuntimeData(data, false, false);
        hasLoadedFromDataStore = true;
        hasUnsavedChanges = false;
        ApplyToBoxHealth(fillHealth);
        NotifyProgressChanged();
        return cachedData;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        EnsureService();

        if (UsesRemoteAuthoritativeStorage)
        {
            EnsureAuthoritativeRuntimeData();
            hasUnsavedChanges = false;
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        await EnsureLoadedFromDataStoreAsync(false, cancellationToken);
        await dataStore.SaveAsync(GetRuntimeDataCopy(), cancellationToken);
        hasUnsavedChanges = false;
    }

    public void EnsureLoadedFromDataStore(bool fillHealth = false)
    {
        EnsureLoadedFromDataStoreAsync(fillHealth).GetAwaiter().GetResult();
    }

    public async Task<BoxProgressData> EnsureLoadedFromDataStoreAsync(
        bool fillHealth = false,
        CancellationToken cancellationToken = default)
    {
        if (UsesRemoteAuthoritativeStorage)
        {
            EnsureAuthoritativeRuntimeData();
            ApplyToBoxHealth(fillHealth);
            return cachedData;
        }

        if (!hasLoadedFromDataStore)
        {
            return await LoadAsync(fillHealth, cancellationToken);
        }

        return EnsureProgressData();
    }

    public void SetRuntimeData(BoxProgressData progressData)
    {
        ThrowIfServerOwnedMutation();
        SetRuntimeData(progressData, false, true);
    }

    public void SetRuntimeData(BoxProgressData progressData, bool markDirty)
    {
        ThrowIfServerOwnedMutation();
        SetRuntimeData(progressData, markDirty, true);
    }

    /// <summary>
    /// Applies the committed server aggregate to the live Box only. The
    /// server has already validated level bounds, default skin, and unlock
    /// rules, so this path intentionally does not fill missing skins from a
    /// local catalog or persist a JSON cache.
    /// </summary>
    public void ApplyAuthoritativeBoxSnapshot(RemoteBoxState remoteBox)
    {
        if (!RemoteEconomyProjection.IsBoxStateComplete(remoteBox))
        {
            throw new InvalidOperationException("The server Box snapshot is incomplete.");
        }

        SetRuntimeData(
            RemoteEconomyProjection.CreateAuthoritativeBoxProgress(remoteBox),
            markDirty: false,
            notifyChanged: true,
            synchronizeRegisteredSkins: false);
    }

    public BoxProgressData GetRuntimeDataCopy()
    {
        return CloneProgressData(EnsureProgressData());
    }

    public void SetDataStore(IBoxProgressDataStore nextDataStore)
    {
        dataStore = nextDataStore;
        hasLoadedFromDataStore = false;
    }

    public bool CanUpgrade()
    {
        return !IsMaxLevel;
    }

    public bool CanUpgradeWithGold(CurrencyManager currencyManager)
    {
        return CanUpgrade()
            && currencyManager != null
            && currencyManager.Gold >= NextUpgradeCost;
    }

    public bool TryUpgrade()
    {
        if (ShouldRejectServerOwnedMutation)
        {
            return false;
        }

        if (!CanUpgrade())
        {
            return false;
        }

        SetLevel(Level + 1, true);
        return true;
    }

    public bool TryUpgradeWithGold(CurrencyManager currencyManager)
    {
        if (ShouldRejectServerOwnedMutation)
        {
            return false;
        }

        if (!CanUpgradeWithGold(currencyManager))
        {
            return false;
        }

        int upgradeCost = NextUpgradeCost;
        if (!currencyManager.TrySpendGold(upgradeCost))
        {
            return false;
        }

        return TryUpgrade();
    }

    public void SetLevel(int level, bool fillHealth)
    {
        if (ShouldRejectServerOwnedMutation)
        {
            throw new InvalidOperationException(
                "Server-owned Box level must be changed through the configured full-snapshot flow.");
        }

        EnsureLoadedFromDataStore();
        BoxProgressData data = EnsureProgressData();
        int nextLevel = ClampLevel(level);
        if (data.level == nextLevel)
        {
            ApplyToBoxHealth(fillHealth);
            return;
        }

        data.level = nextLevel;
        MarkDirty();
        ApplyToBoxHealth(fillHealth);
        NotifyProgressChanged();
    }

    public bool IsSkinUnlocked(BoxSkinSO skin)
    {
        if (skin == null || string.IsNullOrWhiteSpace(skin.SkinId))
        {
            return false;
        }

        return IsSkinUnlocked(skin.SkinId);
    }

    public bool IsSkinUnlocked(string skinId)
    {
        if (string.IsNullOrWhiteSpace(skinId))
        {
            return false;
        }

        EnsureProgressData();
        BoxSkinProgressData skinProgress = FindSkinProgress(skinId);
        return skinProgress != null && skinProgress.isUnlocked;
    }

    public bool IsSkinSelected(BoxSkinSO skin)
    {
        return skin != null
            && !string.IsNullOrWhiteSpace(skin.SkinId)
            && IsSkinSelected(skin.SkinId);
    }

    public bool IsSkinSelected(string skinId)
    {
        if (string.IsNullOrWhiteSpace(skinId))
        {
            return false;
        }

        return string.Equals(EnsureProgressData().selectedSkinId, skinId, StringComparison.Ordinal);
    }

    public bool TrySelectSkin(BoxSkinSO skin)
    {
        return skin != null && TrySelectSkin(skin.SkinId);
    }

    public bool TrySelectSkin(string skinId)
    {
        if (ShouldRejectServerOwnedMutation)
        {
            return false;
        }

        EnsureLoadedFromDataStore();

        if (!IsSkinUnlocked(skinId))
        {
            return false;
        }

        BoxProgressData data = EnsureProgressData();
        if (string.Equals(data.selectedSkinId, skinId, StringComparison.Ordinal))
        {
            return true;
        }

        data.selectedSkinId = skinId;
        MarkDirty();
        NotifyProgressChanged();
        return true;
    }

    public bool UnlockSkin(BoxSkinSO skin)
    {
        return skin != null && UnlockSkin(skin.SkinId);
    }

    public bool UnlockSkin(string skinId)
    {
        if (ShouldRejectServerOwnedMutation)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(skinId))
        {
            return false;
        }

        EnsureLoadedFromDataStore();
        BoxSkinSO skin = GetBoxSkinManager() != null ? GetBoxSkinManager().GetSkinById(skinId) : null;
        if (skin == null)
        {
            return false;
        }

        BoxSkinProgressData skinProgress = FindOrCreateSkinProgress(skinId, skin.IsDefaultSkin);
        if (skinProgress.isUnlocked)
        {
            return true;
        }

        skinProgress.isUnlocked = true;
        MarkDirty();
        NotifyProgressChanged();
        return true;
    }

    public BoxSkinSO GetSelectedSkin()
    {
        BoxProgressData data = EnsureProgressData();
        BoxSkinManager skinManager = GetBoxSkinManager();
        if (skinManager == null)
        {
            return null;
        }

        BoxSkinSO selectedSkin = skinManager.GetSkinById(data.selectedSkinId);
        return selectedSkin != null ? selectedSkin : skinManager.GetDefaultSkin();
    }

    public void ApplyToBoxHealth(bool fillHealth)
    {
        if (boxHealth == null)
        {
            boxHealth = FindFirstObjectByType<Box_Health>(FindObjectsInactive.Include);
        }

        if (boxHealth == null)
        {
            return;
        }

        int maxHealth = cachedData != null
            ? GetMaxHealthForLevel(cachedData.level)
            : MaxHealth;
        boxHealth.SetMaxHealth(maxHealth, fillHealth);
    }

    public static int ClampLevel(int level)
    {
        return Mathf.Clamp(level, MinLevel, MaxLevel);
    }

    public static int GetMaxHealthForLevel(int level)
    {
        int clampedLevel = ClampLevel(level);
        if (clampedLevel >= MaxLevel)
        {
            return MaxLevelMaxHealth;
        }

        return BaseMaxHealth + ((clampedLevel - MinLevel) * MaxHealthIncreasePerLevel);
    }

    public static int GetUpgradeCostForLevel(int level)
    {
        int clampedLevel = ClampLevel(level);
        if (clampedLevel >= MaxLevel)
        {
            return 0;
        }

        if (ServerBalanceCache.TryGetBoxUpgradeGold(clampedLevel, out int serverCost))
        {
            return serverCost;
        }

        return BaseUpgradeCost + ((clampedLevel - MinLevel) * UpgradeCostIncreasePerLevel);
    }

    BoxProgressData EnsureProgressData()
    {
        EnsureService();
        if (UsesRemoteAuthoritativeStorage)
        {
            if (cachedData == null)
            {
                EnsureAuthoritativeRuntimeData();
            }
            return cachedData;
        }

        EnsureRuntimeData();
        SyncSkinProgressWithRegisteredSkins();
        return cachedData;
    }

    void EnsureRuntimeData()
    {
        if (cachedData == null)
        {
            cachedData = new BoxProgressData();
        }

        NormalizeRuntimeData(cachedData);
    }

    void EnsureService()
    {
        if (dataStore == null && !UsesRemoteAuthoritativeStorage)
        {
            dataStore = new LocalBoxProgressDataStore();
        }
    }

    bool UsesRemoteAuthoritativeStorage => BackendSession.UsesServerOnlyStorage
        || RemoteEconomyCoordinator.IsBoxProgressEnabledForCurrentBuild;

    bool ShouldRejectServerOwnedMutation => UsesRemoteAuthoritativeStorage
        && !RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled;

    void EnsureAuthoritativeRuntimeData()
    {
        if (cachedData != null)
        {
            return;
        }

        RemoteEconomySnapshotResponse snapshot;
        if (BackendSession.UsesServerOnlyStorage)
        {
            snapshot = BackendSession.GetServerOnlyEconomySnapshotOrThrow();
        }
        else
        {
            snapshot = RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot;
        }

        if (snapshot?.box == null)
        {
            throw new InvalidOperationException(
                "Server-owned Box progress is unavailable before the economy snapshot is ready.");
        }

        SetRuntimeData(
            RemoteEconomyProjection.CreateAuthoritativeBoxProgress(snapshot.box),
            markDirty: false,
            notifyChanged: false,
            synchronizeRegisteredSkins: false);
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
    }

    void ThrowIfServerOwnedMutation()
    {
        if (ShouldRejectServerOwnedMutation)
        {
            throw new InvalidOperationException(
                "Server-owned Box progress cannot be changed before its runtime snapshot is available.");
        }
    }

    void NotifyProgressChanged()
    {
        ProgressChanged?.Invoke(this);
    }

    void SyncSkinProgressWithRegisteredSkins()
    {
        BoxProgressData data = EnsureProgressDataWithoutSkinSync();
        data.skins ??= new List<BoxSkinProgressData>();

        BoxSkinManager skinManager = GetBoxSkinManager();
        if (skinManager == null)
        {
            return;
        }

        bool changed = false;

        foreach (BoxSkinSO skin in skinManager.GetSortedSkins())
        {
            if (skin == null || string.IsNullOrWhiteSpace(skin.SkinId))
            {
                continue;
            }

            BoxSkinProgressData skinProgress = FindOrCreateSkinProgress(skin.SkinId, skin.IsDefaultSkin);
            if (skin.IsDefaultSkin && !skinProgress.isUnlocked)
            {
                skinProgress.isUnlocked = true;
                changed = true;
            }
        }

        Dictionary<string, BoxSkinProgressData> skinProgressById = new();
        for (int i = data.skins.Count - 1; i >= 0; i--)
        {
            BoxSkinProgressData skinProgress = data.skins[i];
            if (skinProgress == null || string.IsNullOrWhiteSpace(skinProgress.skinId))
            {
                data.skins.RemoveAt(i);
                changed = true;
                continue;
            }

            if (skinProgressById.TryGetValue(skinProgress.skinId, out BoxSkinProgressData existingProgress))
            {
                existingProgress.isUnlocked |= skinProgress.isUnlocked;
                data.skins.RemoveAt(i);
                changed = true;
                continue;
            }

            skinProgressById.Add(skinProgress.skinId, skinProgress);
        }

        if (!IsSelectedSkinValid(data))
        {
            BoxSkinSO defaultSkin = skinManager.GetDefaultSkin();
            data.selectedSkinId = defaultSkin != null ? defaultSkin.SkinId : string.Empty;
            changed = true;
        }

        if (changed)
        {
            MarkDirty();
        }
    }

    BoxProgressData EnsureProgressDataWithoutSkinSync()
    {
        EnsureService();
        EnsureRuntimeData();
        return cachedData;
    }

    void SetRuntimeData(
        BoxProgressData progressData,
        bool markDirty,
        bool notifyChanged,
        bool synchronizeRegisteredSkins = true)
    {
        cachedData = CloneProgressData(progressData);
        NormalizeRuntimeData(cachedData);
        if (synchronizeRegisteredSkins && !UsesRemoteAuthoritativeStorage)
        {
            SyncSkinProgressWithRegisteredSkins();
        }
        hasLoadedFromDataStore = true;
        hasUnsavedChanges = markDirty;
        ApplyToBoxHealth(false);

        if (notifyChanged)
        {
            NotifyProgressChanged();
        }
    }

    static void NormalizeRuntimeData(BoxProgressData data)
    {
        if (data == null)
        {
            return;
        }

        if (data.schemaVersion < 2)
        {
            data.schemaVersion = 2;
        }

        data.level = ClampLevel(data.level);
        data.skins ??= new List<BoxSkinProgressData>();
    }

    static BoxProgressData CloneProgressData(BoxProgressData source)
    {
        if (source == null)
        {
            return new BoxProgressData();
        }

        BoxProgressData clone = new()
        {
            schemaVersion = source.schemaVersion,
            level = source.level,
            selectedSkinId = source.selectedSkinId,
            skins = new List<BoxSkinProgressData>()
        };

        if (source.skins == null)
        {
            return clone;
        }

        foreach (BoxSkinProgressData skinProgress in source.skins)
        {
            if (skinProgress == null)
            {
                continue;
            }

            clone.skins.Add(new BoxSkinProgressData
            {
                skinId = skinProgress.skinId,
                isUnlocked = skinProgress.isUnlocked
            });
        }

        return clone;
    }

    bool IsSelectedSkinValid(BoxProgressData data)
    {
        if (data == null || string.IsNullOrWhiteSpace(data.selectedSkinId))
        {
            return false;
        }

        BoxSkinProgressData selectedProgress = FindSkinProgress(data.selectedSkinId);
        BoxSkinManager skinManager = GetBoxSkinManager();
        return selectedProgress != null
            && selectedProgress.isUnlocked
            && skinManager != null
            && skinManager.GetSkinById(data.selectedSkinId) != null;
    }

    BoxSkinProgressData FindSkinProgress(string skinId)
    {
        BoxProgressData data = EnsureProgressDataWithoutSkinSync();
        if (data.skins == null)
        {
            return null;
        }

        foreach (BoxSkinProgressData skinProgress in data.skins)
        {
            if (skinProgress != null && string.Equals(skinProgress.skinId, skinId, StringComparison.Ordinal))
            {
                return skinProgress;
            }
        }

        return null;
    }

    BoxSkinProgressData FindOrCreateSkinProgress(string skinId, bool isUnlocked)
    {
        BoxSkinProgressData skinProgress = FindSkinProgress(skinId);
        if (skinProgress != null)
        {
            return skinProgress;
        }

        BoxProgressData data = EnsureProgressDataWithoutSkinSync();
        data.skins ??= new List<BoxSkinProgressData>();

        skinProgress = new BoxSkinProgressData
        {
            skinId = skinId,
            isUnlocked = isUnlocked
        };
        data.skins.Add(skinProgress);
        MarkDirty();
        return skinProgress;
    }

    BoxSkinManager GetBoxSkinManager()
    {
        if (boxSkinManager == null)
        {
            boxSkinManager = FindFirstObjectByType<BoxSkinManager>(FindObjectsInactive.Include);
        }

        return boxSkinManager;
    }
}
