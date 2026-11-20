using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class LocalCurrencyDataStore : ICurrencyDataStore
{
    const string FileName = "currency.json";
    readonly string saveDirectoryPath;

    public LocalCurrencyDataStore(string saveDirectoryPath = null)
    {
        this.saveDirectoryPath = saveDirectoryPath;
    }

    public string FilePath => Path.Combine(saveDirectoryPath ?? GetSaveDirectoryPath(), FileName);

    public Task<CurrencyData> LoadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(LoadLocal());
    }

    public Task SaveAsync(CurrencyData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveLocal(data);
        return Task.CompletedTask;
    }

    CurrencyData LoadLocal()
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

    void SaveLocal(CurrencyData data)
    {
        CurrencyData normalizedData = Normalize(data);
        string directoryPath = Path.GetDirectoryName(FilePath);

        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        string json = JsonUtility.ToJson(normalizedData, true);
        PlayerAccountReset.ThrowIfBlocked();
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, json);
        if (File.Exists(FilePath)) File.Replace(temporary, FilePath, null);
        else File.Move(temporary, FilePath);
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
        data.gem = Mathf.Max(-CurrencyManager.MaxStoredEnergy, data.gem);
        data.normalKey = Mathf.Max(0, data.normalKey);
        data.epicKey = Mathf.Max(0, data.epicKey);
        data.dungeonKey = Mathf.Max(0, data.dungeonKey);
        data.nowEnerge = Mathf.Max(0, data.nowEnerge);
        data.energyPurchaseDayKey ??= string.Empty;
        data.energyPurchasesToday = Mathf.Max(0, data.energyPurchasesToday);
        data.energyAdDayKey ??= string.Empty;
        data.energyAdsClaimedToday = Mathf.Max(0, data.energyAdsClaimedToday);
        data.rewardedAdClaims ??= Array.Empty<RewardedAdClaimState>();
        data.energeRecoveryTimeRemained = Mathf.Max(0f, data.energeRecoveryTimeRemained);
        data.lastUpdatedUnixTime = Math.Max(0, data.lastUpdatedUnixTime);
        return data;
    }

    static CurrencyData CreateDefaultData()
    {
        return new CurrencyData
        {
            dungeonKey = NewPlayerBaselineV2.InitialDungeonKey,
            nowEnerge = NewPlayerBaselineV2.InitialEnergy
        };
    }

    static string GetSaveDirectoryPath()
    {
        return PlayerDataCacheDirectory.GetSaveDirectoryPath();
    }
}
