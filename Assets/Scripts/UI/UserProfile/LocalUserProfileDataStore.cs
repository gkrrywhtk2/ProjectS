using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalUserProfileDataStore : IUserProfileDataStore
{
    const string FileName = "user_profile.json";
    const int CurrentSchemaVersion = 3;
    const string DefaultUserName = "Player";
    readonly string saveDirectoryPath;

    public LocalUserProfileDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<UserProfileData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(UserProfileData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    UserProfileData LoadLocal()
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

    void SaveLocal(UserProfileData data)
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
        data.highestCombatPower = Mathf.Max(0, data.highestCombatPower);
        NormalizeProfileIcons(data);
        return data;
    }

    static void NormalizeProfileIcons(UserProfileData data)
    {
        data.equippedProfileIconId = data.equippedProfileIconId?.Trim() ?? string.Empty;
        data.unlockedProfileIconIds ??= new List<string>();

        HashSet<string> uniqueIconIds = new(StringComparer.Ordinal);
        for (int index = data.unlockedProfileIconIds.Count - 1; index >= 0; index--)
        {
            string iconId = data.unlockedProfileIconIds[index]?.Trim();
            if (string.IsNullOrEmpty(iconId) || !uniqueIconIds.Add(iconId))
            {
                data.unlockedProfileIconIds.RemoveAt(index);
                continue;
            }

            data.unlockedProfileIconIds[index] = iconId;
        }
    }

    static UserProfileData CreateDefaultData()
    {
        return new UserProfileData
        {
            schemaVersion = CurrentSchemaVersion,
            uid = CreateTemporaryUid(),
            userName = DefaultUserName,
            level = 1,
            exp = 0,
            highestCombatPower = 0,
            equippedProfileIconId = string.Empty,
            unlockedProfileIconIds = new List<string>()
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
