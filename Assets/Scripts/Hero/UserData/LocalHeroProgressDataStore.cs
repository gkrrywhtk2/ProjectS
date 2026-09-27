using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalHeroProgressDataStore : IHeroProgressDataStore
{
    const string FileName = "hero_progress.json";
    readonly string saveDirectoryPath;

    public LocalHeroProgressDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<UserHeroCollectionData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(UserHeroCollectionData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    UserHeroCollectionData LoadLocal()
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

            UserHeroCollectionData data = JsonUtility.FromJson<UserHeroCollectionData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalHeroProgressDataStore] Failed to load hero progress data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    void SaveLocal(UserHeroCollectionData data)
    {
        UserHeroCollectionData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static UserHeroCollectionData Normalize(UserHeroCollectionData data)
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

        if (data.selectedHeroId == null)
        {
            data.selectedHeroId = string.Empty;
        }

        foreach (HeroProgressData hero in data.heroes)
        {
            if (hero == null)
            {
                continue;
            }

            hero.level = Mathf.Max(1, hero.level);
            hero.exp = Mathf.Max(0, hero.exp);
        }

        return data;
    }

    static UserHeroCollectionData CreateDefaultData()
    {
        return new UserHeroCollectionData();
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
