using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalSkillProgressDataStore : ISkillProgressDataStore
{
    const string FileName = "skill_progress.json";
    const int CurrentSchemaVersion = 2;
    readonly string saveDirectoryPath;

    public LocalSkillProgressDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<UserSkillCollectionData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(UserSkillCollectionData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    UserSkillCollectionData LoadLocal()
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

    void SaveLocal(UserSkillCollectionData data)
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
