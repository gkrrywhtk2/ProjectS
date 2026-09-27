using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalRuneInventoryDataStore : IRuneInventoryDataStore
{
    const string FileName = "rune_inventory.json";
    readonly string saveDirectoryPath;

    public LocalRuneInventoryDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<RuneInventoryCollectionData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(RuneInventoryCollectionData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    RuneInventoryCollectionData LoadLocal()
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

            RuneInventoryCollectionData data = JsonUtility.FromJson<RuneInventoryCollectionData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalRuneInventoryDataStore] Failed to load rune inventory data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    void SaveLocal(RuneInventoryCollectionData data)
    {
        RuneInventoryCollectionData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static RuneInventoryCollectionData Normalize(RuneInventoryCollectionData data)
    {
        data ??= CreateDefaultData();

        if (data.schemaVersion <= 0)
        {
            data.schemaVersion = 1;
        }

        if (data.ownedRunes == null || data.ownedRunes.Length != RuneManager.MaxOwnedRuneInventoryCount)
        {
            OwnedRuneSaveData[] normalizedRunes = new OwnedRuneSaveData[RuneManager.MaxOwnedRuneInventoryCount];
            if (data.ownedRunes != null)
            {
                int copyCount = Mathf.Min(data.ownedRunes.Length, normalizedRunes.Length);
                for (int index = 0; index < copyCount; index++)
                {
                    normalizedRunes[index] = data.ownedRunes[index];
                }
            }

            data.ownedRunes = normalizedRunes;
        }

        return data;
    }

    static RuneInventoryCollectionData CreateDefaultData()
    {
        return new RuneInventoryCollectionData();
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
