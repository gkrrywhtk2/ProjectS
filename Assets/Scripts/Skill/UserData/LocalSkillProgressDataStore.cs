using System;
using System.IO;
using UnityEngine;

public class LocalSkillProgressDataStore : ISkillProgressDataStore
{
    const string FileName = "skill_progress.json";
    const int CurrentSchemaVersion = 2;

    public string FilePath => Path.Combine(GetSaveDirectoryPath(), FileName);

    public UserSkillCollectionData Load()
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

            UserSkillCollectionData data = JsonUtility.FromJson<UserSkillCollectionData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalSkillProgressDataStore] Failed to load skill progress data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    public void Save(UserSkillCollectionData data)
    {
        UserSkillCollectionData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static UserSkillCollectionData Normalize(UserSkillCollectionData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        int loadedSchemaVersion = data.schemaVersion;
        if (loadedSchemaVersion <= 0)
        {
            loadedSchemaVersion = 1;
        }

        data.schemaVersion = CurrentSchemaVersion;

        if (data.skills == null)
        {
            data.skills = new();
        }

        foreach (SkillProgressData skill in data.skills)
        {
            if (skill == null)
            {
                continue;
            }

            skill.skillId = Mathf.Max(0, skill.skillId);
            if (loadedSchemaVersion < CurrentSchemaVersion)
            {
                skill.level--;
            }

            skill.level = Mathf.Max(0, skill.level);
            skill.exp = Mathf.Max(0, skill.exp);
        }

        return data;
    }

    static UserSkillCollectionData CreateDefaultData()
    {
        return new UserSkillCollectionData();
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
