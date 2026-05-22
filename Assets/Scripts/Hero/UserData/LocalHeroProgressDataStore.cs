using System;
using System.IO;
using UnityEngine;

public class LocalHeroProgressDataStore : IHeroProgressDataStore
{
    const string FileName = "hero_progress.json";

    public string FilePath => Path.Combine(Application.dataPath, "..", "Docs", FileName);

    public UserHeroCollectionData Load()
    {
        if (!File.Exists(FilePath))
        {
            UserHeroCollectionData defaultData = CreateDefaultData();
            Save(defaultData);
            return defaultData;
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                UserHeroCollectionData defaultData = CreateDefaultData();
                Save(defaultData);
                return defaultData;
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

    public void Save(UserHeroCollectionData data)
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
}
