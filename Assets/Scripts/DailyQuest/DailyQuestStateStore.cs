using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class DailyQuestProgressData
{
    public string questId = string.Empty;
    public float progress;
    public bool claimed;
}

[Serializable]
public sealed class DailyQuestStateData
{
    public int schemaVersion = 1;
    public string dayKey = string.Empty;
    public string[] selectedQuestIds = Array.Empty<string>();
    public DailyQuestProgressData[] questProgress = Array.Empty<DailyQuestProgressData>();
    public bool allQuestsRewardClaimed;
}

public interface IDailyQuestStateStore
{
    DailyQuestStateData Load();
    void Save(DailyQuestStateData state);
}

public sealed class PlayerPrefsDailyQuestStateStore : IDailyQuestStateStore
{
    private readonly string key;

    public PlayerPrefsDailyQuestStateStore(string key)
    {
        this.key = string.IsNullOrWhiteSpace(key)
            ? "project_s.daily_quests.state"
            : key;
#if UNITY_EDITOR
        this.key = EditorFirstLaunchTest.IsolatePreference(this.key);
#endif
    }

    public DailyQuestStateData Load()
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
            DailyQuestStateData state = JsonUtility.FromJson<DailyQuestStateData>(json);
            if (state == null)
            {
                return null;
            }

            state.selectedQuestIds ??= Array.Empty<string>();
            state.questProgress ??= Array.Empty<DailyQuestProgressData>();
            return state;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DailyQuestStateStore] Failed to load state: {exception.Message}");
            return null;
        }
    }

    public void Save(DailyQuestStateData state)
    {
        if (state == null)
        {
            return;
        }

        state.selectedQuestIds ??= Array.Empty<string>();
        state.questProgress ??= Array.Empty<DailyQuestProgressData>();
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetString(key, JsonUtility.ToJson(state));
        PlayerPrefs.Save();
    }
}

[Serializable]
internal sealed class DailyQuestClaimCountOutboxData
{
    public string[] requestIds = Array.Empty<string>();
}

/// <summary>
/// Durable local queue for daily-quest claim-count updates that have not yet
/// reached the backend. It is intentionally separate from daily progress so
/// a reset at midnight cannot discard pending database writes.
/// </summary>
public sealed class PlayerPrefsDailyQuestClaimCountOutbox
{
    const string DefaultKey = "project_s.daily_quests.claim_count_outbox";

    readonly string key;

    public PlayerPrefsDailyQuestClaimCountOutbox(string key = DefaultKey)
    {
        this.key = string.IsNullOrWhiteSpace(key) ? DefaultKey : key;
#if UNITY_EDITOR
        this.key = EditorFirstLaunchTest.IsolatePreference(this.key);
#endif
    }

    public string Enqueue(bool saveImmediately = true)
    {
        List<string> requestIds = LoadRequestIds();
        string requestId = Guid.NewGuid().ToString("N");
        requestIds.Add(requestId);
        SaveRequestIds(requestIds, saveImmediately);
        return requestId;
    }

    public string Peek()
    {
        List<string> requestIds = LoadRequestIds();
        return requestIds.Count > 0 ? requestIds[0] : null;
    }

    public bool Remove(string requestId)
    {
        if (string.IsNullOrWhiteSpace(requestId))
        {
            return false;
        }

        List<string> requestIds = LoadRequestIds();
        bool removed = requestIds.Remove(requestId);
        if (removed)
        {
            SaveRequestIds(requestIds, true);
        }

        return removed;
    }

    List<string> LoadRequestIds()
    {
        if (!PlayerPrefs.HasKey(key))
        {
            return new List<string>();
        }

        string json = PlayerPrefs.GetString(key, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<string>();
        }

        try
        {
            DailyQuestClaimCountOutboxData data = JsonUtility.FromJson<DailyQuestClaimCountOutboxData>(json);
            List<string> requestIds = new();
            if (data?.requestIds == null)
            {
                return requestIds;
            }

            foreach (string requestId in data.requestIds)
            {
                if (!string.IsNullOrWhiteSpace(requestId))
                {
                    requestIds.Add(requestId);
                }
            }

            return requestIds;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[DailyQuestStateStore] Failed to load claim-count outbox: {exception.Message}");
            return new List<string>();
        }
    }

    void SaveRequestIds(List<string> requestIds, bool saveImmediately)
    {
        DailyQuestClaimCountOutboxData data = new()
        {
            requestIds = requestIds != null ? requestIds.ToArray() : Array.Empty<string>()
        };
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetString(key, JsonUtility.ToJson(data));
        if (saveImmediately)
        {
            PlayerPrefs.Save();
        }
    }
}
