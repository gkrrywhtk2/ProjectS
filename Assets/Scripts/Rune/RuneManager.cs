using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public class HeroRuneEquipData
{
    public string heroId;
    public OwnedRuneData[] equippedRunes = new OwnedRuneData[RuneManager.MaxRuneSlotCount];
}

public class RuneManager : MonoBehaviour
{
    public const int MaxRuneSlotCount = 6;
    public const int MaxRuneInventorySlotCount = 100;
    public const int MaxOwnedRuneInventoryCount = 1000;

    public RuneData[] runeDatas;
    [Header("Rune Grade Visuals")]
    public Color[] rankColors;
    public Sprite[] rankLabels;

    [SerializeField] private List<HeroRuneEquipData> heroRuneEquipData = new();
    [SerializeField] private OwnedRuneData[] inventoryRunes = new OwnedRuneData[MaxOwnedRuneInventoryCount];

    IRuneEquipDataStore dataStore;
    IRuneInventoryDataStore inventoryDataStore;
    bool isLoaded;
    bool isInventoryLoaded;
    bool hasUnsavedChanges;
    bool hasUnsavedInventoryChanges;

    public IReadOnlyList<HeroRuneEquipData> HeroRuneEquipData => heroRuneEquipData;
    public int InventoryCount => GetInventoryCount();
    public bool IsInventoryFull => GetInventoryStackCount() >= MaxRuneInventorySlotCount;
    public bool HasUnsavedChanges => hasUnsavedChanges;
    public bool HasUnsavedInventoryChanges => hasUnsavedInventoryChanges;
    public event Action<string> RuneEquipmentChanged;
    public event Action RuneInventoryChanged;

    /// <summary>
    /// A detached list of the local inventory instances used by the explicit
    /// legacy migration.  It deliberately exposes neither the fixed 1,000-slot
    /// JSON layout nor a mutator for gameplay code.
    /// </summary>
    public IReadOnlyList<OwnedRuneData> GetInventoryOwnedRunesSnapshot()
    {
        EnsureInventoryLoaded();
        List<OwnedRuneData> snapshot = new();
        if (inventoryRunes == null)
        {
            return snapshot;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                continue;
            }

            snapshot.Add(new OwnedRuneData
            {
                ownedRuneId = ownedRuneData.ownedRuneId,
                runeData = ownedRuneData.runeData
            });
        }

        return snapshot;
    }

    /// <summary>
    /// Replaces the in-memory rune projection with the server-confirmed
    /// aggregate. No UI caller can use this method to manufacture a new
    /// authoritative rune instance.
    /// </summary>
    public void ApplyAuthoritativeRuneSnapshot(
        RemoteRuneState remoteState,
        IReadOnlyList<RemoteRuneInstance> remoteRuneInstances)
    {
        if (remoteState == null)
        {
            throw new ArgumentNullException(nameof(remoteState));
        }

        if (remoteRuneInstances == null)
        {
            throw new ArgumentNullException(nameof(remoteRuneInstances));
        }

        Dictionary<string, RuneData> runeLookup = BuildRuneLookup();
        Dictionary<string, HeroRuneEquipData> equipmentByHeroId = new(StringComparer.Ordinal);
        List<HeroRuneEquipData> nextEquipment = new();
        OwnedRuneData[] nextInventory = new OwnedRuneData[MaxOwnedRuneInventoryCount];
        HashSet<string> ownedRuneIds = new(StringComparer.Ordinal);
        int nextInventoryIndex = 0;

        if (remoteState.equipment != null)
        {
            foreach (RemoteRuneEquipment equipment in remoteState.equipment)
            {
                if (equipment == null || string.IsNullOrWhiteSpace(equipment.heroId))
                {
                    continue;
                }

                GetOrCreateEquipment(equipment.heroId, equipmentByHeroId, nextEquipment);
            }
        }

        foreach (RemoteRuneInstance remoteRune in remoteRuneInstances)
        {
            if (remoteRune == null
                || string.IsNullOrWhiteSpace(remoteRune.ownedRuneId)
                || string.IsNullOrWhiteSpace(remoteRune.runeDefinitionId)
                || !ownedRuneIds.Add(remoteRune.ownedRuneId))
            {
                throw new InvalidOperationException("The server returned an invalid or duplicate rune instance.");
            }

            if (!runeLookup.TryGetValue(remoteRune.runeDefinitionId, out RuneData runeData))
            {
                throw new InvalidOperationException(
                    $"The server returned unknown rune content '{remoteRune.runeDefinitionId}'.");
            }

            OwnedRuneData ownedRuneData = new()
            {
                ownedRuneId = remoteRune.ownedRuneId,
                runeData = runeData
            };

            if (string.Equals(remoteRune.location, RemoteRuneLocation.Inventory, StringComparison.Ordinal))
            {
                if (nextInventoryIndex >= nextInventory.Length)
                {
                    throw new InvalidOperationException("The server returned more runes than the local cache supports.");
                }

                nextInventory[nextInventoryIndex++] = ownedRuneData;
                continue;
            }

            if (!string.Equals(remoteRune.location, RemoteRuneLocation.Equipped, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(remoteRune.equippedHeroId)
                || remoteRune.equippedSlotIndex < 0
                || remoteRune.equippedSlotIndex >= MaxRuneSlotCount)
            {
                throw new InvalidOperationException("The server returned an invalid equipped rune location.");
            }

            HeroRuneEquipData equipment = GetOrCreateEquipment(
                remoteRune.equippedHeroId,
                equipmentByHeroId,
                nextEquipment);
            if (equipment.equippedRunes[remoteRune.equippedSlotIndex] != null)
            {
                throw new InvalidOperationException("The server returned multiple runes for one equipment slot.");
            }

            equipment.equippedRunes[remoteRune.equippedSlotIndex] = ownedRuneData;
        }

        heroRuneEquipData = nextEquipment;
        inventoryRunes = nextInventory;
        isLoaded = true;
        isInventoryLoaded = true;
        hasUnsavedChanges = !BackendSession.UsesServerOnlyStorage;
        hasUnsavedInventoryChanges = !BackendSession.UsesServerOnlyStorage;

        // Listeners may create missing hero entries while recalculating stats.
        // Notify from a stable snapshot so that those additions do not abort
        // the authoritative projection before the rest of the game can load.
        foreach (HeroRuneEquipData equipment in heroRuneEquipData.ToArray())
        {
            RuneEquipmentChanged?.Invoke(equipment.heroId);
        }

        RuneInventoryChanged?.Invoke();
    }

    void Awake()
    {
        if (!BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalRuneEquipDataStore();
            inventoryDataStore = new LocalRuneInventoryDataStore();
        }
    }

    public void Load()
    {
        LoadAsync().GetAwaiter().GetResult();
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await LoadAsync((IEnumerable<HeroData>)null, cancellationToken);
        await LoadInventoryAsync(cancellationToken);
    }

    public async Task EnsureRuntimeCacheLoadedAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        await EnsureLoadedAsync(heroDataCollection, cancellationToken);
        await EnsureInventoryLoadedAsync(cancellationToken);
    }

    public void Load(IEnumerable<HeroData> heroDataCollection)
    {
        LoadAsync(heroDataCollection).GetAwaiter().GetResult();
    }

    public async Task LoadAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            EnsureHeroRuneDataEntries(heroDataCollection);
            return;
        }

        dataStore ??= new LocalRuneEquipDataStore();
        RuneEquipCollectionData data = await dataStore.LoadAsync(cancellationToken);
        ApplySaveDataToCache(data);
        isLoaded = true;
        EnsureHeroRuneDataEntries(heroDataCollection);
        hasUnsavedChanges = false;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        await EnsureLoadedAsync(null, cancellationToken);
        await EnsureInventoryLoadedAsync(cancellationToken);
        dataStore ??= new LocalRuneEquipDataStore();
        await dataStore.SaveAsync(BuildSaveDataFromCache(), cancellationToken);
        inventoryDataStore ??= new LocalRuneInventoryDataStore();
        await inventoryDataStore.SaveAsync(BuildInventorySaveDataFromCache(), cancellationToken);
        hasUnsavedChanges = false;
        hasUnsavedInventoryChanges = false;
    }

    public void LoadInventory()
    {
        LoadInventoryAsync().GetAwaiter().GetResult();
    }

    public async Task LoadInventoryAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        inventoryDataStore ??= new LocalRuneInventoryDataStore();
        RuneInventoryCollectionData data = await inventoryDataStore.LoadAsync(cancellationToken);
        ApplyInventorySaveDataToCache(data);
        isInventoryLoaded = true;
        hasUnsavedInventoryChanges = EnsureUniqueInventoryOwnedRuneIds();
    }

    public void SetDataStores(
        IRuneEquipDataStore nextEquipDataStore,
        IRuneInventoryDataStore nextInventoryDataStore)
    {
        dataStore = nextEquipDataStore;
        inventoryDataStore = nextInventoryDataStore;
        if (!BackendSession.UsesServerOnlyStorage)
        {
            dataStore ??= new LocalRuneEquipDataStore();
            inventoryDataStore ??= new LocalRuneInventoryDataStore();
        }
        heroRuneEquipData = new List<HeroRuneEquipData>();
        inventoryRunes = new OwnedRuneData[MaxOwnedRuneInventoryCount];
        isLoaded = false;
        isInventoryLoaded = false;
        hasUnsavedChanges = false;
        hasUnsavedInventoryChanges = false;
    }

    public Color GetRuneGradeColor(RuneGrade grade)
    {
        int gradeIndex = GetGradeIndex(grade);
        if (rankColors != null && gradeIndex >= 0 && gradeIndex < rankColors.Length)
        {
            return rankColors[gradeIndex];
        }

        return Color.white;
    }

    public Sprite GetRuneGradeLabelSprite(RuneGrade grade)
    {
        int gradeIndex = GetGradeIndex(grade);
        if (rankLabels != null && gradeIndex >= 0 && gradeIndex < rankLabels.Length)
        {
            return rankLabels[gradeIndex];
        }

        return null;
    }

    public string GetRuneGradeRomanLevel(RuneGrade grade)
    {
        switch (grade)
        {
            case RuneGrade.Grade1:
                return "I";
            case RuneGrade.Grade2:
                return "II";
            case RuneGrade.Grade3:
                return "III";
            case RuneGrade.Grade4:
                return "IV";
            case RuneGrade.Grade5:
                return "V";
            case RuneGrade.Grade6:
                return "VI";
            default:
                return "I";
        }
    }

    public void EnsureHeroRuneData(IEnumerable<HeroData> heroDataCollection)
    {
        EnsureLoaded(heroDataCollection);
        EnsureHeroRuneDataEntries(heroDataCollection);
    }

    void EnsureHeroRuneDataEntries(IEnumerable<HeroData> heroDataCollection)
    {
        if (heroDataCollection == null)
        {
            return;
        }
        
        foreach (HeroData heroData in heroDataCollection)
        {
            if (heroData == null || string.IsNullOrWhiteSpace(heroData.HeroId))
            {
                continue;
            }

            EnsureHeroRuneDataEntry(heroData.HeroId);
        }
    }

    public HeroRuneEquipData EnsureHeroRuneData(string heroId)
    {
        EnsureLoaded(null);
        return EnsureHeroRuneDataEntry(heroId);
    }

    HeroRuneEquipData EnsureHeroRuneDataEntry(string heroId)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        HeroRuneEquipData equipData = FindHeroRuneData(heroId);
        if (equipData == null)
        {
            equipData = new HeroRuneEquipData
            {
                heroId = heroId
            };
            heroRuneEquipData.Add(equipData);
            hasUnsavedChanges = true;
        }

        NormalizeEquipData(equipData);
        return equipData;
    }

    public RuneData GetEquippedRune(string heroId, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount)
        {
            return null;
        }

        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        return equipData?.equippedRunes[slotIndex]?.runeData;
    }

    public string GetEquippedOwnedRuneId(string heroId, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount)
        {
            return string.Empty;
        }

        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        return equipData != null && equipData.equippedRunes[slotIndex] != null
            ? equipData.equippedRunes[slotIndex].ownedRuneId
            : string.Empty;
    }

    public bool IsRuneEquipped(string heroId, int slotIndex)
    {
        return GetEquippedRune(heroId, slotIndex) != null;
    }

    public IReadOnlyList<RuneData> GetEquippedRunes(string heroId)
    {
        List<RuneData> equippedRunes = new();
        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        if (equipData == null || equipData.equippedRunes == null)
        {
            return equippedRunes;
        }

        foreach (OwnedRuneData ownedRuneData in equipData.equippedRunes)
        {
            RuneData runeData = ownedRuneData != null ? ownedRuneData.runeData : null;
            if (runeData != null)
            {
                equippedRunes.Add(runeData);
            }
        }

        return equippedRunes;
    }

    public bool TryEquipRune(string heroId, int slotIndex, RuneData runeData)
    {
        string ownedRuneId = FindFirstInventoryOwnedRuneId(runeData);
        return TryEquipRune(heroId, slotIndex, ownedRuneId);
    }

    public bool TryEquipRune(string heroId, int slotIndex, string ownedRuneId)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount || string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return false;
        }

        EnsureInventoryLoaded();
        OwnedRuneData ownedRuneData = GetInventoryOwnedRune(ownedRuneId);
        if (ownedRuneData == null)
        {
            return false;
        }

        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        if (equipData == null)
        {
            return false;
        }

        OwnedRuneData previousEquippedRune = equipData.equippedRunes[slotIndex];
        RemoveInventoryRune(ownedRuneData.ownedRuneId);
        equipData.equippedRunes[slotIndex] = ownedRuneData;
        TryReturnEquippedRuneToInventory(previousEquippedRune);
        hasUnsavedChanges = true;
        hasUnsavedInventoryChanges = true;
        RuneEquipmentChanged?.Invoke(heroId);
        RuneInventoryChanged?.Invoke();
        return true;
    }

    public bool TryEquipRuneToFirstAvailableSlot(string heroId, string ownedRuneId, int heroLevel)
    {
        if (string.IsNullOrWhiteSpace(heroId) || string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return false;
        }

        for (int slotIndex = 0; slotIndex < MaxRuneSlotCount; slotIndex++)
        {
            if (!IsSlotUnlocked(heroLevel, slotIndex))
            {
                continue;
            }

            if (GetEquippedRune(heroId, slotIndex) != null)
            {
                continue;
            }

            return TryEquipRune(heroId, slotIndex, ownedRuneId);
        }

        return false;
    }

    public bool HasAvailableRuneSlot(string heroId, int heroLevel)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            return false;
        }

        for (int slotIndex = 0; slotIndex < MaxRuneSlotCount; slotIndex++)
        {
            if (!IsSlotUnlocked(heroLevel, slotIndex))
            {
                continue;
            }

            if (GetEquippedRune(heroId, slotIndex) == null)
            {
                return true;
            }
        }

        return false;
    }

    public bool TryUnequipRune(string heroId, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount)
        {
            return false;
        }

        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        if (equipData == null || equipData.equippedRunes[slotIndex] == null)
        {
            return false;
        }

        if (!TryReturnEquippedRuneToInventory(equipData.equippedRunes[slotIndex]))
        {
            return false;
        }

        equipData.equippedRunes[slotIndex] = null;
        hasUnsavedChanges = true;
        hasUnsavedInventoryChanges = true;
        RuneEquipmentChanged?.Invoke(heroId);
        RuneInventoryChanged?.Invoke();
        return true;
    }

    public OwnedRuneData GetInventoryRuneAt(int slotIndex)
    {
        EnsureInventoryLoaded();
        if (slotIndex < 0 || slotIndex >= MaxOwnedRuneInventoryCount)
        {
            return null;
        }

        return IsValidOwnedRuneData(inventoryRunes[slotIndex]) ? inventoryRunes[slotIndex] : null;
    }

    public List<RuneInventoryStackData> GetInventoryRuneStacks(Predicate<OwnedRuneData> filter = null)
    {
        EnsureInventoryLoaded();

        List<RuneInventoryStackData> stacks = new();
        Dictionary<string, RuneInventoryStackData> stackByRuneId = new();
        if (inventoryRunes == null)
        {
            return stacks;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (!IsValidOwnedRuneData(ownedRuneData) || (filter != null && !filter(ownedRuneData)))
            {
                continue;
            }

            string runeId = GetInventoryStackKey(ownedRuneData);

            if (!stackByRuneId.TryGetValue(runeId, out RuneInventoryStackData stack))
            {
                stack = new RuneInventoryStackData
                {
                    representativeRune = ownedRuneData
                };
                stackByRuneId.Add(runeId, stack);
                stacks.Add(stack);
            }

            stack.count++;
        }

        return stacks;
    }

    public void CompactInventory()
    {
        EnsureInventoryLoaded();
        if (inventoryRunes == null)
        {
            return;
        }

        OwnedRuneData[] compactedRunes = new OwnedRuneData[MaxOwnedRuneInventoryCount];
        int nextIndex = 0;

        for (int index = 0; index < inventoryRunes.Length; index++)
        {
            OwnedRuneData ownedRuneData = inventoryRunes[index];
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                continue;
            }

            if (nextIndex < compactedRunes.Length)
            {
                compactedRunes[nextIndex] = ownedRuneData;
                nextIndex++;
            }
        }

        bool hasChanged = false;
        for (int index = 0; index < inventoryRunes.Length; index++)
        {
            if (!ReferenceEquals(inventoryRunes[index], compactedRunes[index]))
            {
                hasChanged = true;
                break;
            }
        }

        inventoryRunes = compactedRunes;

        if (hasChanged)
        {
            hasUnsavedInventoryChanges = true;
            RuneInventoryChanged?.Invoke();
        }
    }

    public void SortInventoryByGradeDescending()
    {
        SortInventory(CompareInventoryRuneByGradeDescending);
    }

    public void SortInventoryByEffectType()
    {
        SortInventory(CompareInventoryRuneByEffectType);
    }

    public bool TryAddRuneToInventory(RuneData runeData)
    {
        if (runeData == null)
        {
            return false;
        }

        return TryAddOwnedRuneToInventory(new OwnedRuneData
        {
            ownedRuneId = Guid.NewGuid().ToString("N"),
            runeData = runeData
        });
    }

    public bool CanAddRunesToInventory(IReadOnlyList<RuneData> runeDataCollection)
    {
        EnsureInventoryLoaded();
        if (runeDataCollection == null || runeDataCollection.Count == 0)
        {
            return true;
        }

        int emptyOwnedRuneSlotCount = 0;
        HashSet<string> inventoryStackKeys = new();
        if (inventoryRunes != null)
        {
            for (int index = 0; index < inventoryRunes.Length; index++)
            {
                OwnedRuneData ownedRuneData = inventoryRunes[index];
                if (!IsValidOwnedRuneData(ownedRuneData))
                {
                    emptyOwnedRuneSlotCount++;
                    continue;
                }

                inventoryStackKeys.Add(GetInventoryStackKey(ownedRuneData));
            }
        }

        if (runeDataCollection.Count > emptyOwnedRuneSlotCount)
        {
            return false;
        }

        int additionalStackCount = 0;
        for (int index = 0; index < runeDataCollection.Count; index++)
        {
            RuneData runeData = runeDataCollection[index];
            if (runeData == null)
            {
                return false;
            }

            string stackKey = GetInventoryStackKey(new OwnedRuneData { runeData = runeData });
            if (string.IsNullOrWhiteSpace(stackKey) || !inventoryStackKeys.Add(stackKey))
            {
                continue;
            }

            additionalStackCount++;
        }

        return inventoryStackKeys.Count <= MaxRuneInventorySlotCount
            && GetInventoryStackCount() + additionalStackCount <= MaxRuneInventorySlotCount;
    }

    public bool TryAddRandomRuneToInventoryForTest()
    {
        if (runeDatas == null || runeDatas.Length == 0)
        {
            Debug.LogWarning("[RuneManager] Failed to add random rune for test. runeDatas is empty.", this);
            return false;
        }

        List<RuneData> availableRunes = new();
        foreach (RuneData runeData in runeDatas)
        {
            if (CanAddRuneToInventory(runeData))
            {
                availableRunes.Add(runeData);
            }
        }

        if (availableRunes.Count == 0)
        {
            Debug.LogWarning($"[RuneManager] Failed to add random rune for test. No addable RuneData exists. Inventory Slots: {InventoryCount}/{MaxRuneInventorySlotCount}", this);
            return false;
        }

        RuneData selectedRune = availableRunes[UnityEngine.Random.Range(0, availableRunes.Count)];
        bool didAdd = TryAddRuneToInventory(selectedRune);
        if (didAdd)
        {
            Debug.Log($"[RuneManager] Added random rune for test. RuneId: {selectedRune.RuneId}, Name: {selectedRune.RuneName}, Grade: {selectedRune.Grade}, Inventory Slots: {InventoryCount}/{MaxRuneInventorySlotCount}", this);
        }
        else
        {
            Debug.LogWarning($"[RuneManager] Failed to add selected random rune for test. RuneId: {selectedRune.RuneId}, Name: {selectedRune.RuneName}", this);
        }

        return didAdd;
    }

    public void AddRandomRuneToInventoryForTest()
    {
        TryAddRandomRuneToInventoryForTest();
    }

    public bool CanUseAsFusionTarget(OwnedRuneData ownedRuneData)
    {
        RuneData runeData = ownedRuneData != null ? ownedRuneData.runeData : null;
        if (runeData == null || (int)runeData.Grade >= (int)RuneGrade.Grade6)
        {
            return false;
        }

        return GetFusionResultRune(runeData) != null;
    }

    public bool CanUseAsFusionIngredient(RuneData targetRuneData, OwnedRuneData ingredientRuneData)
    {
        RuneData runeData = ingredientRuneData != null ? ingredientRuneData.runeData : null;
        if (targetRuneData == null || runeData == null)
        {
            return false;
        }

        return IsSameFusionSourceRune(targetRuneData, runeData);
    }

    public RuneData GetFusionResultRune(RuneData sourceRuneData)
    {
        if (sourceRuneData == null || runeDatas == null || (int)sourceRuneData.Grade >= (int)RuneGrade.Grade6)
        {
            return null;
        }

        RuneGrade nextGrade = (RuneGrade)((int)sourceRuneData.Grade + 1);
        foreach (RuneData runeData in runeDatas)
        {
            if (runeData == null || runeData.Grade != nextGrade)
            {
                continue;
            }

            if (HasSamePrimaryEffect(sourceRuneData, runeData))
            {
                return runeData;
            }
        }

        return null;
    }

    public bool TryFuseRunesWithGold(string targetOwnedRuneId, string ingredientOwnedRuneId1,
        string ingredientOwnedRuneId2, CurrencyManager currency, int goldCost, out OwnedRuneData resultRune)
    {
        resultRune = null;
        if (currency == null || goldCost < 0 || !currency.TrySpendGold(goldCost)) return false;
        if (TryFuseRunes(targetOwnedRuneId, ingredientOwnedRuneId1, ingredientOwnedRuneId2, out resultRune)) return true;
        currency.AddGold(goldCost);
        return false;
    }

    public bool TryFuseRunes(string targetOwnedRuneId, string ingredientOwnedRuneId1, string ingredientOwnedRuneId2, out OwnedRuneData resultRune)
    {
        resultRune = null;
        if (string.IsNullOrWhiteSpace(targetOwnedRuneId)
            || string.IsNullOrWhiteSpace(ingredientOwnedRuneId1)
            || string.IsNullOrWhiteSpace(ingredientOwnedRuneId2)
            || string.Equals(targetOwnedRuneId, ingredientOwnedRuneId1, StringComparison.Ordinal)
            || string.Equals(targetOwnedRuneId, ingredientOwnedRuneId2, StringComparison.Ordinal)
            || string.Equals(ingredientOwnedRuneId1, ingredientOwnedRuneId2, StringComparison.Ordinal))
        {
            return false;
        }

        EnsureInventoryLoaded();
        OwnedRuneData targetRune = GetInventoryOwnedRune(targetOwnedRuneId);
        OwnedRuneData ingredientRune1 = GetInventoryOwnedRune(ingredientOwnedRuneId1);
        OwnedRuneData ingredientRune2 = GetInventoryOwnedRune(ingredientOwnedRuneId2);
        if (targetRune == null || ingredientRune1 == null || ingredientRune2 == null)
        {
            return false;
        }

        RuneData resultRuneData = GetFusionResultRune(targetRune.runeData);
        if (resultRuneData == null
            || !CanUseAsFusionIngredient(targetRune.runeData, ingredientRune1)
            || !CanUseAsFusionIngredient(targetRune.runeData, ingredientRune2))
        {
            return false;
        }

        resultRune = new OwnedRuneData
        {
            ownedRuneId = Guid.NewGuid().ToString("N"),
            runeData = resultRuneData
        };

        RemoveInventoryRune(targetOwnedRuneId);
        RemoveInventoryRune(ingredientOwnedRuneId1);
        RemoveInventoryRune(ingredientOwnedRuneId2);
        TryAddOwnedRuneToInventory(resultRune);
        CompactInventory();
        hasUnsavedInventoryChanges = true;
        RuneInventoryChanged?.Invoke();
        return true;
    }

    public bool TrySellInventoryRune(string ownedRuneId, out int sellPrice)
    {
        sellPrice = 0;
        EnsureInventoryLoaded();

        OwnedRuneData ownedRuneData = GetInventoryOwnedRune(ownedRuneId);
        if (!IsValidOwnedRuneData(ownedRuneData))
        {
            return false;
        }

        sellPrice = ownedRuneData.runeData != null ? Mathf.Max(0, ownedRuneData.runeData.SellPrice) : 0;
        RemoveInventoryRune(ownedRuneId);
        CompactInventory();
        hasUnsavedInventoryChanges = true;
        RuneInventoryChanged?.Invoke();
        return true;
    }

    public bool IsSlotUnlocked(int heroLevel, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount)
        {
            return false;
        }

        if (slotIndex <= 2)
        {
            return true;
        }

        if (slotIndex == 3)
        {
            return heroLevel >= 5;
        }

        if (slotIndex == 4)
        {
            return heroLevel >= 10;
        }

        return heroLevel >= 15;
    }

    void EnsureLoaded(IEnumerable<HeroData> heroDataCollection)
    {
        if (isLoaded)
        {
            return;
        }

        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            EnsureHeroRuneDataEntries(heroDataCollection);
            return;
        }

        Load(heroDataCollection);
    }

    async Task EnsureLoadedAsync(
        IEnumerable<HeroData> heroDataCollection,
        CancellationToken cancellationToken = default)
    {
        if (!isLoaded)
        {
            if (BackendSession.UsesServerOnlyStorage)
            {
                EnsureServerOnlySnapshotApplied();
                EnsureHeroRuneDataEntries(heroDataCollection);
                return;
            }

            await LoadAsync(heroDataCollection, cancellationToken);
        }
    }

    void EnsureInventoryLoaded()
    {
        if (isInventoryLoaded)
        {
            return;
        }

        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        LoadInventory();
    }

    async Task EnsureInventoryLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (!isInventoryLoaded)
        {
            if (BackendSession.UsesServerOnlyStorage)
            {
                EnsureServerOnlySnapshotApplied();
                return;
            }

            await LoadInventoryAsync(cancellationToken);
        }
    }

    void EnsureServerOnlySnapshotApplied()
    {
        if (!BackendSession.UsesServerOnlyStorage || (isLoaded && isInventoryLoaded))
        {
            return;
        }

        RemoteEconomySnapshotResponse snapshot = BackendSession.GetServerOnlyEconomySnapshotOrThrow();
        if (snapshot.runes == null)
        {
            throw new InvalidOperationException(
                "The server-only startup snapshot is missing its rune aggregate.");
        }

        ApplyAuthoritativeRuneSnapshot(
            snapshot.runes,
            snapshot.runeInstances ?? Array.Empty<RemoteRuneInstance>());
    }

    void ApplySaveDataToCache(RuneEquipCollectionData data)
    {
        heroRuneEquipData = new List<HeroRuneEquipData>();
        if (data == null || data.heroes == null)
        {
            return;
        }

        foreach (HeroRuneEquipSaveData saveData in data.heroes)
        {
            if (saveData == null || string.IsNullOrWhiteSpace(saveData.heroId))
            {
                continue;
            }

            HeroRuneEquipData equipData = new HeroRuneEquipData
            {
                heroId = saveData.heroId
            };
            NormalizeEquipData(equipData);

            if (saveData.equippedRunes != null && HasAnyOwnedRune(saveData.equippedRunes))
            {
                int copyCount = Mathf.Min(saveData.equippedRunes.Length, equipData.equippedRunes.Length);
                for (int index = 0; index < copyCount; index++)
                {
                    equipData.equippedRunes[index] = CreateOwnedRuneData(saveData.equippedRunes[index]);
                }
            }
            else
            {
                string[] sourceIds = saveData.equippedOwnedRuneIds != null && HasAnyValue(saveData.equippedOwnedRuneIds)
                    ? saveData.equippedOwnedRuneIds
                    : saveData.equippedRuneIds;

                if (sourceIds != null)
                {
                    int copyCount = Mathf.Min(sourceIds.Length, equipData.equippedRunes.Length);
                    for (int index = 0; index < copyCount; index++)
                    {
                        string legacyId = sourceIds[index];
                        RuneData runeData = FindRuneDataByLegacyOwnedRuneId(legacyId);
                        if (runeData != null)
                        {
                            equipData.equippedRunes[index] = new OwnedRuneData
                            {
                                ownedRuneId = legacyId,
                                runeData = runeData
                            };
                        }
                    }
                }
            }

            heroRuneEquipData.Add(equipData);
        }
    }

    RuneEquipCollectionData BuildSaveDataFromCache()
    {
        RuneEquipCollectionData data = new RuneEquipCollectionData();
        if (heroRuneEquipData == null)
        {
            return data;
        }

        foreach (HeroRuneEquipData equipData in heroRuneEquipData)
        {
            if (equipData == null || string.IsNullOrWhiteSpace(equipData.heroId))
            {
                continue;
            }

            NormalizeEquipData(equipData);

            HeroRuneEquipSaveData saveData = new HeroRuneEquipSaveData
            {
                heroId = equipData.heroId
            };

            for (int index = 0; index < MaxRuneSlotCount; index++)
            {
                OwnedRuneData ownedRuneData = equipData.equippedRunes[index];
                if (ownedRuneData == null)
                {
                    continue;
                }

                saveData.equippedRunes[index] = new OwnedRuneSaveData
                {
                    ownedRuneId = ownedRuneData.ownedRuneId,
                    runeId = ownedRuneData.runeData != null ? ownedRuneData.runeData.RuneId : string.Empty
                };
                saveData.equippedOwnedRuneIds[index] = ownedRuneData.ownedRuneId ?? string.Empty;
            }

            data.heroes.Add(saveData);
        }

        return data;
    }

    Dictionary<string, RuneData> BuildRuneLookup()
    {
        Dictionary<string, RuneData> lookup = new();
        if (runeDatas == null)
        {
            return lookup;
        }

        foreach (RuneData runeData in runeDatas)
        {
            if (runeData == null || string.IsNullOrWhiteSpace(runeData.RuneId))
            {
                continue;
            }

            lookup[runeData.RuneId] = runeData;
        }

        return lookup;
    }

    RuneData GetRuneDataByOwnedRuneId(string ownedRuneId)
    {
        if (string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return null;
        }

        OwnedRuneData inventoryRune = GetInventoryOwnedRune(ownedRuneId);
        if (inventoryRune != null)
        {
            return inventoryRune.runeData;
        }

        return FindRuneDataByLegacyOwnedRuneId(ownedRuneId);
    }

    RuneData FindRuneDataByLegacyOwnedRuneId(string ownedRuneId)
    {
        Dictionary<string, RuneData> runeLookup = BuildRuneLookup();
        return runeLookup.TryGetValue(ownedRuneId, out RuneData runeData) ? runeData : null;
    }

    void ApplyInventorySaveDataToCache(RuneInventoryCollectionData data)
    {
        inventoryRunes = new OwnedRuneData[MaxOwnedRuneInventoryCount];

        if (data == null)
        {
            return;
        }

        if (data.ownedRunes == null)
        {
            return;
        }

        int copyCount = Mathf.Min(data.ownedRunes.Length, inventoryRunes.Length);
        for (int index = 0; index < copyCount; index++)
        {
            inventoryRunes[index] = CreateOwnedRuneData(data.ownedRunes[index]);
        }
    }

    RuneInventoryCollectionData BuildInventorySaveDataFromCache()
    {
        RuneInventoryCollectionData data = new RuneInventoryCollectionData
        {
        };

        int copyCount = Mathf.Min(inventoryRunes != null ? inventoryRunes.Length : 0, data.ownedRunes.Length);
        for (int index = 0; index < copyCount; index++)
        {
            OwnedRuneData ownedRuneData = inventoryRunes[index];
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                continue;
            }

            data.ownedRunes[index] = new OwnedRuneSaveData
            {
                ownedRuneId = ownedRuneData.ownedRuneId,
                runeId = ownedRuneData.runeData != null ? ownedRuneData.runeData.RuneId : string.Empty
            };
        }

        return data;
    }

    OwnedRuneData CreateOwnedRuneData(OwnedRuneSaveData saveData)
    {
        if (saveData == null || string.IsNullOrWhiteSpace(saveData.ownedRuneId) || string.IsNullOrWhiteSpace(saveData.runeId))
        {
            return null;
        }

        Dictionary<string, RuneData> runeLookup = BuildRuneLookup();
        if (!runeLookup.TryGetValue(saveData.runeId, out RuneData runeData))
        {
            return null;
        }

        return new OwnedRuneData
        {
            ownedRuneId = saveData.ownedRuneId,
            runeData = runeData
        };
    }

    OwnedRuneData GetInventoryOwnedRune(string ownedRuneId)
    {
        if (inventoryRunes == null || string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return null;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                continue;
            }

            if (string.Equals(ownedRuneData.ownedRuneId, ownedRuneId, StringComparison.Ordinal))
            {
                return ownedRuneData;
            }
        }

        return null;
    }

    string FindFirstInventoryOwnedRuneId(RuneData runeData)
    {
        EnsureInventoryLoaded();
        if (runeData == null || inventoryRunes == null)
        {
            return string.Empty;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (IsValidOwnedRuneData(ownedRuneData) && ownedRuneData.runeData == runeData)
            {
                return ownedRuneData.ownedRuneId;
            }
        }

        return string.Empty;
    }

    bool TryAddOwnedRuneToInventory(OwnedRuneData ownedRuneData)
    {
        EnsureInventoryLoaded();
        if (ownedRuneData == null || ownedRuneData.runeData == null || string.IsNullOrWhiteSpace(ownedRuneData.ownedRuneId))
        {
            return false;
        }

        if (!HasInventoryStackForRune(ownedRuneData.runeData) && GetInventoryStackCount() >= MaxRuneInventorySlotCount)
        {
            return false;
        }

        for (int index = 0; index < MaxOwnedRuneInventoryCount; index++)
        {
            if (IsValidOwnedRuneData(inventoryRunes[index]))
            {
                continue;
            }

            inventoryRunes[index] = ownedRuneData;
            hasUnsavedInventoryChanges = true;
            RuneInventoryChanged?.Invoke();
            return true;
        }

        return false;
    }

    bool EnsureUniqueInventoryOwnedRuneIds()
    {
        if (inventoryRunes == null)
        {
            return false;
        }

        bool hasChanged = false;
        HashSet<string> usedOwnedRuneIds = new();
        for (int index = 0; index < inventoryRunes.Length; index++)
        {
            OwnedRuneData ownedRuneData = inventoryRunes[index];
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                if (ownedRuneData != null)
                {
                    inventoryRunes[index] = null;
                    hasChanged = true;
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(ownedRuneData.ownedRuneId) || usedOwnedRuneIds.Contains(ownedRuneData.ownedRuneId))
            {
                ownedRuneData.ownedRuneId = Guid.NewGuid().ToString("N");
                hasChanged = true;
            }

            usedOwnedRuneIds.Add(ownedRuneData.ownedRuneId);
        }

        return hasChanged;
    }

    int GetInventoryCount()
    {
        return GetInventoryStackCount();
    }

    int GetInventoryStackCount()
    {
        EnsureInventoryLoaded();
        return GetInventoryRuneStacks().Count;
    }

    void RemoveInventoryRune(string ownedRuneId)
    {
        if (inventoryRunes == null || string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return;
        }

        for (int index = 0; index < inventoryRunes.Length; index++)
        {
            OwnedRuneData ownedRuneData = inventoryRunes[index];
            if (!IsValidOwnedRuneData(ownedRuneData) || !string.Equals(ownedRuneData.ownedRuneId, ownedRuneId, StringComparison.Ordinal))
            {
                continue;
            }

            inventoryRunes[index] = null;
            return;
        }
    }

    bool TryReturnEquippedRuneToInventory(OwnedRuneData ownedRuneData)
    {
        if (ownedRuneData == null)
        {
            return true;
        }

        return TryAddOwnedRuneToInventory(ownedRuneData);
    }

    bool CanAddRuneToInventory(RuneData runeData)
    {
        EnsureInventoryLoaded();
        if (runeData == null || !HasEmptyOwnedRuneSlot())
        {
            return false;
        }

        return HasInventoryStackForRune(runeData) || GetInventoryStackCount() < MaxRuneInventorySlotCount;
    }

    bool HasEmptyOwnedRuneSlot()
    {
        if (inventoryRunes == null)
        {
            return false;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                return true;
            }
        }

        return false;
    }

    bool HasInventoryStackForRune(RuneData runeData)
    {
        if (runeData == null || inventoryRunes == null)
        {
            return false;
        }

        string targetStackKey = GetInventoryStackKey(new OwnedRuneData { runeData = runeData });
        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (!IsValidOwnedRuneData(ownedRuneData))
            {
                continue;
            }

            if (string.Equals(GetInventoryStackKey(ownedRuneData), targetStackKey, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    bool IsValidOwnedRuneData(OwnedRuneData ownedRuneData)
    {
        return ownedRuneData != null && ownedRuneData.runeData != null && !string.IsNullOrWhiteSpace(ownedRuneData.ownedRuneId);
    }

    void SortInventory(Comparison<OwnedRuneData> comparison)
    {
        EnsureInventoryLoaded();
        if (inventoryRunes == null || comparison == null)
        {
            return;
        }

        List<OwnedRuneData> sortedRunes = new();
        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (ownedRuneData == null || ownedRuneData.runeData == null)
            {
                continue;
            }

            sortedRunes.Add(ownedRuneData);
        }

        sortedRunes.Sort(comparison);

        OwnedRuneData[] sortedInventory = new OwnedRuneData[MaxOwnedRuneInventoryCount];
        for (int index = 0; index < sortedRunes.Count && index < sortedInventory.Length; index++)
        {
            sortedInventory[index] = sortedRunes[index];
        }

        if (!IsSameInventoryOrder(inventoryRunes, sortedInventory))
        {
            inventoryRunes = sortedInventory;
            hasUnsavedInventoryChanges = true;
            RuneInventoryChanged?.Invoke();
        }
        else
        {
            inventoryRunes = sortedInventory;
        }
    }

    int CompareInventoryRuneByGradeDescending(OwnedRuneData left, OwnedRuneData right)
    {
        int gradeCompare = GetRuneGradeValue(right).CompareTo(GetRuneGradeValue(left));
        if (gradeCompare != 0)
        {
            return gradeCompare;
        }

        return CompareInventoryRuneTieBreaker(left, right);
    }

    int CompareInventoryRuneByEffectType(OwnedRuneData left, OwnedRuneData right)
    {
        int effectCompare = GetPrimaryEffectSortValue(left).CompareTo(GetPrimaryEffectSortValue(right));
        if (effectCompare != 0)
        {
            return effectCompare;
        }

        int gradeCompare = GetRuneGradeValue(right).CompareTo(GetRuneGradeValue(left));
        if (gradeCompare != 0)
        {
            return gradeCompare;
        }

        return CompareInventoryRuneTieBreaker(left, right);
    }

    int CompareInventoryRuneTieBreaker(OwnedRuneData left, OwnedRuneData right)
    {
        int effectCompare = GetPrimaryEffectSortValue(left).CompareTo(GetPrimaryEffectSortValue(right));
        if (effectCompare != 0)
        {
            return effectCompare;
        }

        int runeIdCompare = string.Compare(GetRuneId(left), GetRuneId(right), StringComparison.Ordinal);
        if (runeIdCompare != 0)
        {
            return runeIdCompare;
        }

        return string.Compare(
            left != null ? left.ownedRuneId : string.Empty,
            right != null ? right.ownedRuneId : string.Empty,
            StringComparison.Ordinal);
    }

    int GetRuneGradeValue(OwnedRuneData ownedRuneData)
    {
        return ownedRuneData != null && ownedRuneData.runeData != null ? (int)ownedRuneData.runeData.Grade : 0;
    }

    int GetPrimaryEffectSortValue(OwnedRuneData ownedRuneData)
    {
        RuneData runeData = ownedRuneData != null ? ownedRuneData.runeData : null;
        if (runeData == null || runeData.Effects == null || runeData.Effects.Count == 0)
        {
            return int.MaxValue;
        }

        return (int)runeData.Effects[0].EffectType;
    }

    string GetRuneId(OwnedRuneData ownedRuneData)
    {
        return ownedRuneData != null && ownedRuneData.runeData != null ? ownedRuneData.runeData.RuneId : string.Empty;
    }

    string GetInventoryStackKey(OwnedRuneData ownedRuneData)
    {
        string runeId = GetRuneId(ownedRuneData);
        if (!string.IsNullOrWhiteSpace(runeId))
        {
            return runeId;
        }

        return ownedRuneData != null && ownedRuneData.runeData != null
            ? $"instance:{ownedRuneData.runeData.GetInstanceID()}"
            : string.Empty;
    }

    int GetGradeIndex(RuneGrade grade)
    {
        return Mathf.Max(0, (int)grade - 1);
    }

    bool IsSameFusionSourceRune(RuneData left, RuneData right)
    {
        if (left == null || right == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(left.RuneId) && !string.IsNullOrWhiteSpace(right.RuneId))
        {
            return string.Equals(left.RuneId, right.RuneId, StringComparison.Ordinal);
        }

        return left == right;
    }

    bool HasSamePrimaryEffect(RuneData left, RuneData right)
    {
        if (left == null || right == null || left.Effects == null || right.Effects == null || left.Effects.Count == 0 || right.Effects.Count == 0)
        {
            return false;
        }

        RuneEffect leftEffect = left.Effects[0];
        RuneEffect rightEffect = right.Effects[0];
        return leftEffect.EffectType == rightEffect.EffectType && leftEffect.SkillId == rightEffect.SkillId;
    }

    bool IsSameInventoryOrder(OwnedRuneData[] left, OwnedRuneData[] right)
    {
        int leftLength = left != null ? left.Length : 0;
        int rightLength = right != null ? right.Length : 0;
        int count = Mathf.Max(leftLength, rightLength);
        for (int index = 0; index < count; index++)
        {
            string leftId = index < leftLength && left[index] != null ? left[index].ownedRuneId : string.Empty;
            string rightId = index < rightLength && right[index] != null ? right[index].ownedRuneId : string.Empty;
            if (!string.Equals(leftId, rightId, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    bool HasAnyValue(string[] values)
    {
        if (values == null)
        {
            return false;
        }

        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return true;
            }
        }

        return false;
    }

    bool HasAnyOwnedRune(OwnedRuneSaveData[] values)
    {
        if (values == null)
        {
            return false;
        }

        foreach (OwnedRuneSaveData value in values)
        {
            if (value != null && !string.IsNullOrWhiteSpace(value.ownedRuneId))
            {
                return true;
            }
        }

        return false;
    }

    HeroRuneEquipData FindHeroRuneData(string heroId)
    {
        if (heroRuneEquipData == null)
        {
            heroRuneEquipData = new List<HeroRuneEquipData>();
            return null;
        }

        foreach (HeroRuneEquipData equipData in heroRuneEquipData)
        {
            if (equipData == null)
            {
                continue;
            }

            if (string.Equals(equipData.heroId, heroId, StringComparison.Ordinal))
            {
                return equipData;
            }
        }

        return null;
    }

    HeroRuneEquipData GetOrCreateEquipment(
        string heroId,
        Dictionary<string, HeroRuneEquipData> equipmentByHeroId,
        List<HeroRuneEquipData> equipmentList)
    {
        if (string.IsNullOrWhiteSpace(heroId))
        {
            throw new ArgumentException("A hero ID is required for rune equipment.", nameof(heroId));
        }

        if (equipmentByHeroId.TryGetValue(heroId, out HeroRuneEquipData existing))
        {
            return existing;
        }

        HeroRuneEquipData created = new()
        {
            heroId = heroId,
            equippedRunes = new OwnedRuneData[MaxRuneSlotCount]
        };
        equipmentByHeroId.Add(heroId, created);
        equipmentList.Add(created);
        return created;
    }

    void NormalizeEquipData(HeroRuneEquipData equipData)
    {
        if (equipData == null)
        {
            return;
        }

        if (equipData.equippedRunes == null || equipData.equippedRunes.Length != MaxRuneSlotCount)
        {
            OwnedRuneData[] normalizedRunes = new OwnedRuneData[MaxRuneSlotCount];
            if (equipData.equippedRunes != null)
            {
                int copyCount = Mathf.Min(equipData.equippedRunes.Length, normalizedRunes.Length);
                for (int index = 0; index < copyCount; index++)
                {
                    normalizedRunes[index] = equipData.equippedRunes[index];
                }
            }

            equipData.equippedRunes = normalizedRunes;
        }
    }

    void OnValidate()
    {
        if (heroRuneEquipData == null)
        {
            heroRuneEquipData = new List<HeroRuneEquipData>();
        }

        foreach (HeroRuneEquipData equipData in heroRuneEquipData)
        {
            NormalizeEquipData(equipData);
        }

        if (inventoryRunes == null || inventoryRunes.Length != MaxOwnedRuneInventoryCount)
        {
            OwnedRuneData[] normalizedInventory = new OwnedRuneData[MaxOwnedRuneInventoryCount];
            if (inventoryRunes != null)
            {
                int copyCount = Mathf.Min(inventoryRunes.Length, normalizedInventory.Length);
                for (int index = 0; index < copyCount; index++)
                {
                    normalizedInventory[index] = inventoryRunes[index];
                }
            }

            inventoryRunes = normalizedInventory;
        }
    }
}
