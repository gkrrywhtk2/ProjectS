#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

/// <summary>Ephemeral identity and preferences for one DEV first-launch rehearsal.</summary>
public static class EditorFirstLaunchTest
{
    const string Prefix = "ProjectS.EditorFirstLaunch.";
    const string ActiveKey = Prefix + "Active";
    const string RunKey = Prefix + "Run";
    const string SessionKeys = Prefix + "SessionKeys";
    const string PrefKeys = Prefix + "PrefKeys";
    static readonly string[] SharedStringPreferences = {
        ProjectSInitialLanguageResolver.LocalePreferenceKey,
        ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey,
        LoadingHeroMemory.PreferenceKey
    };

    public static bool Active => SessionState.GetBool(ActiveKey, false);

    public static void Begin()
    {
        if (Active) throw new InvalidOperationException("A first-launch test is already active.");
        SessionState.SetString(RunKey, Guid.NewGuid().ToString("N"));
        foreach (string key in SharedStringPreferences)
        {
            SessionState.SetBool(Prefix + "Had." + key, PlayerPrefs.HasKey(key));
            SessionState.SetString(Prefix + "Original." + key, PlayerPrefs.GetString(key, ""));
        }
        SessionState.SetBool(ActiveKey, true);
    }

    static void Track(string listKey, string key)
    {
        string list = SessionState.GetString(listKey, "");
        if (!Array.Exists(list.Split('\n'), item => item == key))
            SessionState.SetString(listKey, list + key + "\n");
    }

    static string SessionKey(string key) => Prefix + SessionState.GetString(RunKey, "") + "." + key;
    public static string GetString(string key, string fallback = "") => SessionState.GetString(SessionKey(key), fallback);
    public static bool HasKey(string key) => SessionState.GetBool(SessionKey("has." + key), false);
    public static void SetString(string key, string value)
    {
        string name = SessionKey(key), marker = SessionKey("has." + key);
        SessionState.SetString(name, value);
        SessionState.SetBool(marker, true);
        Track(SessionKeys, name); Track(SessionKeys, marker);
    }
    public static void DeleteKey(string key)
    {
        SessionState.EraseString(SessionKey(key));
        SessionState.EraseBool(SessionKey("has." + key));
    }

    // Account-agnostic legacy UI stores must not read or overwrite the normal account.
    public static string IsolatePreference(string key)
    {
        if (!Active) return key;
        string isolated = SessionKey("pref." + key);
        Track(PrefKeys, isolated);
        return isolated;
    }

    public static void End()
    {
        if (!Active) return;
        foreach (string key in SessionState.GetString(PrefKeys, "").Split('\n'))
            if (!string.IsNullOrEmpty(key)) PlayerPrefs.DeleteKey(key);
        foreach (string key in SharedStringPreferences)
        {
            if (SessionState.GetBool(Prefix + "Had." + key, false))
                PlayerPrefs.SetString(key, SessionState.GetString(Prefix + "Original." + key, ""));
            else PlayerPrefs.DeleteKey(key);
            SessionState.EraseBool(Prefix + "Had." + key);
            SessionState.EraseString(Prefix + "Original." + key);
        }
        PlayerPrefs.Save();
        foreach (string key in SessionState.GetString(SessionKeys, "").Split('\n'))
            if (!string.IsNullOrEmpty(key)) { SessionState.EraseString(key); SessionState.EraseBool(key); }
        SessionState.EraseString(SessionKeys); SessionState.EraseString(PrefKeys);
        SessionState.EraseString(RunKey); SessionState.EraseBool(ActiveKey);
    }
}
#endif
