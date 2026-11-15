using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Loads support-email text exported from the source translation workbook.</summary>
public static class CustomerSupportEmailCopy
{
    const string ResourcePath = "Localization/SupportEmailCopy";

    [Serializable]
    sealed class Snapshot
    {
        public int schemaVersion;
        public Entry[] entries;
    }

    [Serializable]
    sealed class Entry
    {
        public string key;
        public Value[] values;
    }

    [Serializable]
    sealed class Value
    {
        public string locale;
        public string text;
    }

    static Dictionary<string, Dictionary<string, string>> entries;
    static bool loadAttempted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        entries = null;
        loadAttempted = false;
    }

    public static string Get(string key, string locale)
    {
        EnsureLoaded();
        if (entries == null || !entries.TryGetValue(key, out var localizedValues)) return null;

        foreach (string candidate in ProjectSLocalization.FallbackCodes(locale))
        {
            if (localizedValues.TryGetValue(candidate, out string value) && !string.IsNullOrWhiteSpace(value))
                return value;
        }
        return null;
    }

    static void EnsureLoaded()
    {
        if (loadAttempted) return;
        loadAttempted = true;
        TextAsset source = Resources.Load<TextAsset>(ResourcePath);
        if (source == null)
        {
            Debug.LogError("Support email translations are missing from Resources: " + ResourcePath);
            return;
        }

        Snapshot snapshot;
        try { snapshot = JsonUtility.FromJson<Snapshot>(source.text); }
        catch (Exception error)
        {
            Debug.LogError("Support email translations could not be read: " + error.Message);
            return;
        }

        entries = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        if (snapshot?.entries == null) return;
        foreach (Entry entry in snapshot.entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.key) || entry.values == null) continue;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Value value in entry.values)
            {
                if (value == null || string.IsNullOrWhiteSpace(value.locale) || string.IsNullOrWhiteSpace(value.text)) continue;
                values[value.locale] = value.text;
            }
            entries[entry.key] = values;
        }
    }
}
