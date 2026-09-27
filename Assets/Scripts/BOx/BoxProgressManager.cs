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
        EnsureRuntimeData();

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
        if (!hasLoadedFromDataStore)
        {
            return await LoadAsync(fillHealth, cancellationToken);
        }

        return EnsureProgressData();
    }

    public void SetRuntimeData(BoxProgressData progressData)
    {
        SetRuntimeData(progressData, false, true);
    }

    public void SetRuntimeData(BoxProgressData progressData, bool markDirty)
    {
        SetRuntimeData(progressData, markDirty, true);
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
        if (!CanUpgrade())
        {
            return false;
        }

        SetLevel(Level + 1, true);
        return true;
    }

    public bool TryUpgradeWithGold(CurrencyManager currencyManager)
    {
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

        boxHealth.SetMaxHealth(MaxHealth, fillHealth);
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

        return BaseUpgradeCost + ((clampedLevel - MinLevel) * UpgradeCostIncreasePerLevel);
    }

    BoxProgressData EnsureProgressData()
    {
        EnsureService();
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
        dataStore ??= new LocalBoxProgressDataStore();
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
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

    void SetRuntimeData(BoxProgressData progressData, bool markDirty, bool notifyChanged)
    {
        cachedData = CloneProgressData(progressData);
        NormalizeRuntimeData(cachedData);
        SyncSkinProgressWithRegisteredSkins();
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
