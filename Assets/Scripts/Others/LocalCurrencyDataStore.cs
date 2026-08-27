using System;
using System.IO;
using UnityEngine;

public class LocalCurrencyDataStore : ICurrencyDataStore
{
    const string FileName = "currency.json";

    public string FilePath => Path.Combine(GetSaveDirectoryPath(), FileName);

    public CurrencyData Load()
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

            CurrencyData data = JsonUtility.FromJson<CurrencyData>(json);
            return Normalize(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[LocalCurrencyDataStore] Failed to load currency data. Using default data. Path: {FilePath}\n{exception}");
            return CreateDefaultData();
        }
    }

    public void Save(CurrencyData data)
    {
        CurrencyData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        File.WriteAllText(FilePath, json);
    }

    static CurrencyData Normalize(CurrencyData data)
    {
        if (data == null)
        {
            data = CreateDefaultData();
        }

        if (data.schemaVersion <= 0)
        {
            data.schemaVersion = 1;
        }

        data.gold = Mathf.Max(0, data.gold);
        data.gem = Mathf.Max(0, data.gem);
        data.normalKey = Mathf.Max(0, data.normalKey);
        data.epicKey = Mathf.Max(0, data.epicKey);
        data.dungeonKey = Mathf.Max(0, data.dungeonKey);
        data.nowEnerge = Mathf.Max(0, data.nowEnerge);
        data.energeRecoveryTimeRemained = Mathf.Max(0f, data.energeRecoveryTimeRemained);
        data.lastUpdatedUnixTime = Math.Max(0, data.lastUpdatedUnixTime);
        return data;
    }

    static CurrencyData CreateDefaultData()
    {
        return new CurrencyData
        {
            nowEnerge = 30
        };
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
