using System;
using System.Collections.Generic;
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

    public RuneData[] runeDatas;
    [SerializeField] private List<HeroRuneEquipData> heroRuneEquipData = new();
    [SerializeField] private OwnedRuneData[] inventoryRunes = new OwnedRuneData[MaxRuneInventorySlotCount];

    IRuneEquipDataStore dataStore;
    IRuneInventoryDataStore inventoryDataStore;
    bool isLoaded;
    bool isInventoryLoaded;
    bool hasUnsavedChanges;
    bool hasUnsavedInventoryChanges;

    public IReadOnlyList<HeroRuneEquipData> HeroRuneEquipData => heroRuneEquipData;
    public int InventoryCount => GetInventoryCount();
    public bool IsInventoryFull => InventoryCount >= MaxRuneInventorySlotCount;
    public bool HasUnsavedChanges => hasUnsavedChanges;
    public bool HasUnsavedInventoryChanges => hasUnsavedInventoryChanges;
    public event Action<string> RuneEquipmentChanged;
    public event Action RuneInventoryChanged;

    void Awake()
    {
        dataStore = new LocalRuneEquipDataStore();
        inventoryDataStore = new LocalRuneInventoryDataStore();
    }

    public void Load()
    {
        Load(null);
        LoadInventory();
    }

    public void Load(IEnumerable<HeroData> heroDataCollection)
    {
        dataStore ??= new LocalRuneEquipDataStore();
        RuneEquipCollectionData data = dataStore.Load();
        ApplySaveDataToCache(data);
        isLoaded = true;
        EnsureHeroRuneDataEntries(heroDataCollection);
        hasUnsavedChanges = false;
    }

    public void Save()
    {
        EnsureLoaded(null);
        EnsureInventoryLoaded();
        dataStore ??= new LocalRuneEquipDataStore();
        dataStore.Save(BuildSaveDataFromCache());
        inventoryDataStore ??= new LocalRuneInventoryDataStore();
        inventoryDataStore.Save(BuildInventorySaveDataFromCache());
        hasUnsavedChanges = false;
        hasUnsavedInventoryChanges = false;
    }

    public void LoadInventory()
    {
        inventoryDataStore ??= new LocalRuneInventoryDataStore();
        RuneInventoryCollectionData data = inventoryDataStore.Load();
        ApplyInventorySaveDataToCache(data);
        isInventoryLoaded = true;
        hasUnsavedInventoryChanges = false;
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
        if (slotIndex < 0 || slotIndex >= MaxRuneInventorySlotCount)
        {
            return null;
        }

        return inventoryRunes[slotIndex];
    }

    public void CompactInventory()
    {
        EnsureInventoryLoaded();
        if (inventoryRunes == null)
        {
            return;
        }

        OwnedRuneData[] compactedRunes = new OwnedRuneData[MaxRuneInventorySlotCount];
        int nextIndex = 0;

        for (int index = 0; index < inventoryRunes.Length; index++)
        {
            OwnedRuneData ownedRuneData = inventoryRunes[index];
            if (ownedRuneData == null)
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

    public bool TryAddRandomRuneToInventoryForTest()
    {
        if (runeDatas == null || runeDatas.Length == 0 || IsInventoryFull)
        {
            return false;
        }

        List<RuneData> availableRunes = new();
        foreach (RuneData runeData in runeDatas)
        {
            if (runeData != null)
            {
                availableRunes.Add(runeData);
            }
        }

        if (availableRunes.Count == 0)
        {
            return false;
        }

        RuneData selectedRune = availableRunes[UnityEngine.Random.Range(0, availableRunes.Count)];
        return TryAddRuneToInventory(selectedRune);
    }

    public void AddRandomRuneToInventoryForTest()
    {
        TryAddRandomRuneToInventoryForTest();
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

        Load(heroDataCollection);
    }

    void EnsureInventoryLoaded()
    {
        if (isInventoryLoaded)
        {
            return;
        }

        LoadInventory();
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
        inventoryRunes = new OwnedRuneData[MaxRuneInventorySlotCount];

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
            if (ownedRuneData == null)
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
            if (ownedRuneData == null)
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
            if (ownedRuneData != null && ownedRuneData.runeData == runeData)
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

        for (int index = 0; index < MaxRuneInventorySlotCount; index++)
        {
            if (inventoryRunes[index] != null)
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

    int GetInventoryCount()
    {
        EnsureInventoryLoaded();
        int count = 0;
        if (inventoryRunes == null)
        {
            return count;
        }

        foreach (OwnedRuneData ownedRuneData in inventoryRunes)
        {
            if (ownedRuneData != null)
            {
                count++;
            }
        }

        return count;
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
            if (ownedRuneData == null || !string.Equals(ownedRuneData.ownedRuneId, ownedRuneId, StringComparison.Ordinal))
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

        OwnedRuneData[] sortedInventory = new OwnedRuneData[MaxRuneInventorySlotCount];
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

        if (inventoryRunes == null || inventoryRunes.Length != MaxRuneInventorySlotCount)
        {
            OwnedRuneData[] normalizedInventory = new OwnedRuneData[MaxRuneInventorySlotCount];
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
