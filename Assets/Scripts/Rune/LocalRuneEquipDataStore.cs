using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalRuneEquipDataStore : IRuneEquipDataStore
{
    const string FileName = "hero_runes.json";
    readonly string saveDirectoryPath;

    public LocalRuneEquipDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<RuneEquipCollectionData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(RuneEquipCollectionData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    RuneEquipCollectionData LoadLocal()
    {
        if (!File.Exists(FilePath))
        {
            return CreateDefaultData();
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateDefaultData();
            }

            RuneEquipCollectionData data = JsonUtility.FromJson<RuneEquipCollectionData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalRuneEquipDataStore] Failed to load rune equip data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    void SaveLocal(RuneEquipCollectionData data)
    {
        RuneEquipCollectionData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static RuneEquipCollectionData Normalize(RuneEquipCollectionData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        if (data.schemaVersion <= 0)
        {
            data.schemaVersion = 1;
        }

        if (data.heroes == null)
        {
            data.heroes = new();
        }

        foreach (HeroRuneEquipSaveData hero in data.heroes)
        {
            if (hero == null)
            {
                continue;
            }

            if (hero.heroId == null)
            {
                hero.heroId = string.Empty;
            }

            if (hero.equippedRuneIds == null || hero.equippedRuneIds.Length != RuneManager.MaxRuneSlotCount)
            {
                string[] normalizedRuneIds = new string[RuneManager.MaxRuneSlotCount];
                if (hero.equippedRuneIds != null)
                {
                    int copyCount = Mathf.Min(hero.equippedRuneIds.Length, normalizedRuneIds.Length);
                    for (int index = 0; index < copyCount; index++)
                    {
                        normalizedRuneIds[index] = hero.equippedRuneIds[index];
                    }
                }

                hero.equippedRuneIds = normalizedRuneIds;
            }

            if (hero.equippedOwnedRuneIds == null || hero.equippedOwnedRuneIds.Length != RuneManager.MaxRuneSlotCount)
            {
                string[] normalizedOwnedRuneIds = new string[RuneManager.MaxRuneSlotCount];
                if (hero.equippedOwnedRuneIds != null)
                {
                    int copyCount = Mathf.Min(hero.equippedOwnedRuneIds.Length, normalizedOwnedRuneIds.Length);
                    for (int index = 0; index < copyCount; index++)
                    {
                        normalizedOwnedRuneIds[index] = hero.equippedOwnedRuneIds[index];
                    }
                }

                hero.equippedOwnedRuneIds = normalizedOwnedRuneIds;
            }

            if (hero.equippedRunes == null || hero.equippedRunes.Length != RuneManager.MaxRuneSlotCount)
            {
                OwnedRuneSaveData[] normalizedRunes = new OwnedRuneSaveData[RuneManager.MaxRuneSlotCount];
                if (hero.equippedRunes != null)
                {
                    int copyCount = Mathf.Min(hero.equippedRunes.Length, normalizedRunes.Length);
                    for (int index = 0; index < copyCount; index++)
                    {
                        normalizedRunes[index] = hero.equippedRunes[index];
                    }
                }

                hero.equippedRunes = normalizedRunes;
            }

            for (int index = 0; index < hero.equippedRuneIds.Length; index++)
            {
                hero.equippedRuneIds[index] ??= string.Empty;
                hero.equippedOwnedRuneIds[index] ??= string.Empty;
            }
        }

        return data;
    }

    static RuneEquipCollectionData CreateDefaultData()
    {
        return new RuneEquipCollectionData();
    }

    static string GetSaveDirectoryPath()
    {
#if UNITY_EDITOR
        return Path.Combine(Application.dataPath, "..", "Docs");
#else
        return Application.persistentDataPath;
#endif
    }
}
