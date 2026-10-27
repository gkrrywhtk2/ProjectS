using UnityEngine;

/// <summary>Presentation acknowledgement only; never grants ownership.</summary>
public static class SkillUnlockNotifications
{
    static string Key(int skillId)
    {
        string account = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        if (string.IsNullOrEmpty(account))
        {
            UserProfileManager profile = Object.FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
            account = profile != null ? profile.Uid : "local";
        }
        string environment = ProjectSBackendSettings.LoadFromResources()?.Environment ?? "local";
        return "PlayerSkillNotice.v1." + environment + "." + account + "." + skillId;
    }

    public static void MarkNew(int skillId)
    {
        string key = Key(skillId);
        if (PlayerPrefs.GetInt(key, 0) == 2) return;
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();
    }

    public static bool IsNew(int skillId) => PlayerPrefs.GetInt(Key(skillId), 0) == 1;

    public static void MarkSeen(int skillId)
    {
        if (PlayerAccountReset.IsBlocking) return;
        PlayerPrefs.SetInt(Key(skillId), 2);
        PlayerPrefs.Save();
    }
}
