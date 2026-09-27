using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalBoxProgressDataStore : IBoxProgressDataStore
{
    const string FileName = "box_progress.json";
    readonly string saveDirectoryPath;

    public LocalBoxProgressDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<BoxProgressData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(BoxProgressData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    BoxProgressData LoadLocal()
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

            BoxProgressData data = JsonUtility.FromJson<BoxProgressData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalBoxProgressDataStore] Failed to load box progress data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    void SaveLocal(BoxProgressData data)
    {
        BoxProgressData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static BoxProgressData Normalize(BoxProgressData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        if (data.schemaVersion < 2)
        {
            data.schemaVersion = 2;
        }

        data.level = BoxProgressManager.ClampLevel(data.level);
        data.skins ??= new System.Collections.Generic.List<BoxSkinProgressData>();
        return data;
    }

    static BoxProgressData CreateDefaultData()
    {
        return new BoxProgressData();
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
