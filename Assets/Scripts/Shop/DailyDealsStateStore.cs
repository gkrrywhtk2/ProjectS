using System;
using UnityEngine;

[Serializable]
public sealed class DailyDealsStateData
{
    public int schemaVersion = 1;
    public string dayKey = string.Empty;
    public int randomSeed;
    public string[] randomItemIds = new string[0];
    public string[] purchasedItemIds = new string[0];
}

public interface IDailyDealsStateStore
{
    DailyDealsStateData Load();
    void Save(DailyDealsStateData state);
}

public sealed class PlayerPrefsDailyDealsStateStore : IDailyDealsStateStore
{
    private readonly string key;

    public PlayerPrefsDailyDealsStateStore(string key)
    {
        this.key = string.IsNullOrWhiteSpace(key)
            ? "project_s.shop.daily_deals.state"
            : key;
#if UNITY_EDITOR
        this.key = EditorFirstLaunchTest.IsolatePreference(this.key);
#endif
    }

    public DailyDealsStateData Load()
    {
        if (!PlayerPrefs.HasKey(key))
        {
            return null;
        }

        string json = PlayerPrefs.GetString(key, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            DailyDealsStateData state = JsonUtility.FromJson<DailyDealsStateData>(json);
            if (state == null)
            {
                return null;
            }

            state.randomItemIds ??= new string[0];
            state.purchasedItemIds ??= new string[0];
            return state;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DailyDealsStateStore] Failed to load state: {exception.Message}");
            return null;
        }
    }

    public void Save(DailyDealsStateData state)
    {
        if (state == null)
        {
            return;
        }

        state.randomItemIds ??= new string[0];
        state.purchasedItemIds ??= new string[0];

        string json = JsonUtility.ToJson(state);
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetString(key, json);
        PlayerPrefs.Save();
    }
}
