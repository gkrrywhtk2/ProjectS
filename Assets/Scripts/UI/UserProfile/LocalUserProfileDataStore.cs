using System;
using System.IO;
using UnityEngine;

public class LocalUserProfileDataStore : IUserProfileDataStore
{
    const string FileName = "user_profile.json";
    const int CurrentSchemaVersion = 1;
    const string DefaultUserName = "Player";

    public string FilePath => Path.Combine(GetSaveDirectoryPath(), FileName);

    public UserProfileData Load()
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

            UserProfileData data = JsonUtility.FromJson<UserProfileData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalUserProfileDataStore] Failed to load user profile data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    public void Save(UserProfileData data)
    {
        UserProfileData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static UserProfileData Normalize(UserProfileData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        data.schemaVersion = CurrentSchemaVersion;

        if (string.IsNullOrWhiteSpace(data.uid))
        {
            data.uid = CreateTemporaryUid();
        }

        if (string.IsNullOrWhiteSpace(data.userName))
        {
            data.userName = DefaultUserName;
        }

        data.level = Mathf.Max(1, data.level);
        data.exp = Mathf.Max(0, data.exp);
        return data;
    }

    static UserProfileData CreateDefaultData()
    {
        return new UserProfileData
        {
            schemaVersion = CurrentSchemaVersion,
            uid = CreateTemporaryUid(),
            userName = DefaultUserName,
            level = 1,
            exp = 0
        };
    }

    static string CreateTemporaryUid()
    {
        return $"LOCAL-{Guid.NewGuid():N}";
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
