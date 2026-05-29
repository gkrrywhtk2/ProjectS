using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class HeroRuneEquipData
{
    public string heroId;
    public RuneData[] equippedRunes = new RuneData[RuneManager.MaxRuneSlotCount];
}

public class RuneManager : MonoBehaviour
{
    public const int MaxRuneSlotCount = 6;

    public RuneData[] runeDatas;
    [SerializeField] private List<HeroRuneEquipData> heroRuneEquipData = new();

    IRuneEquipDataStore dataStore;
    bool isLoaded;
    bool hasUnsavedChanges;

    public IReadOnlyList<HeroRuneEquipData> HeroRuneEquipData => heroRuneEquipData;
    public bool HasUnsavedChanges => hasUnsavedChanges;
    public event Action<string> RuneEquipmentChanged;

    void Awake()
    {
        dataStore = new LocalRuneEquipDataStore();
    }

    public void Load()
    {
        Load(null);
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
        dataStore ??= new LocalRuneEquipDataStore();
        dataStore.Save(BuildSaveDataFromCache());
        hasUnsavedChanges = false;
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
        return equipData?.equippedRunes[slotIndex];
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

        foreach (RuneData runeData in equipData.equippedRunes)
        {
            if (runeData != null)
            {
                equippedRunes.Add(runeData);
            }
        }

        return equippedRunes;
    }

    public bool TryEquipRune(string heroId, int slotIndex, RuneData runeData)
    {
        if (slotIndex < 0 || slotIndex >= MaxRuneSlotCount || runeData == null)
        {
            return false;
        }

        HeroRuneEquipData equipData = EnsureHeroRuneData(heroId);
        if (equipData == null)
        {
            return false;
        }

        equipData.equippedRunes[slotIndex] = runeData;
        hasUnsavedChanges = true;
        RuneEquipmentChanged?.Invoke(heroId);
        return true;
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

        equipData.equippedRunes[slotIndex] = null;
        hasUnsavedChanges = true;
        RuneEquipmentChanged?.Invoke(heroId);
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

        Load(heroDataCollection);
    }

    void ApplySaveDataToCache(RuneEquipCollectionData data)
    {
        heroRuneEquipData = new List<HeroRuneEquipData>();
        if (data == null || data.heroes == null)
        {
            return;
        }

        Dictionary<string, RuneData> runeLookup = BuildRuneLookup();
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

            if (saveData.equippedRuneIds != null)
            {
                int copyCount = Mathf.Min(saveData.equippedRuneIds.Length, equipData.equippedRunes.Length);
                for (int index = 0; index < copyCount; index++)
                {
                    string runeId = saveData.equippedRuneIds[index];
                    if (!string.IsNullOrWhiteSpace(runeId) && runeLookup.TryGetValue(runeId, out RuneData runeData))
                    {
                        equipData.equippedRunes[index] = runeData;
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
                RuneData runeData = equipData.equippedRunes[index];
                saveData.equippedRuneIds[index] = runeData != null ? runeData.RuneId : string.Empty;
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
            RuneData[] normalizedRunes = new RuneData[MaxRuneSlotCount];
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
            return;
        }

        foreach (HeroRuneEquipData equipData in heroRuneEquipData)
        {
            NormalizeEquipData(equipData);
        }
    }
}
