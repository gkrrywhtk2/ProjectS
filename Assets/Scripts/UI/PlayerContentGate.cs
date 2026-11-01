using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Shared UI gate. Authority and permanent grants remain in the profile.</summary>
public static class PlayerContentGate
{
    static UserProfileManager cachedProfile;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetProfileCache() => cachedProfile = null;

    static UserProfileManager Profile
    {
        get
        {
            // Cache the scene owner, not its account data. Account switches still read the current profile.
            if (cachedProfile == null)
                cachedProfile = UnityEngine.Object.FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
            return cachedProfile;
        }
    }
    public static string GetContentId(StageSpawnProfile profile)
    {
        if (profile == null) return PlayerContentAccess.MainStage;
        if (profile.LocalOnlyResult) return PlayerContentAccess.SeasonBoss;
        return profile.StageNumber == 101 ? PlayerContentAccess.DailyGold
            : profile.StageNumber == 102 ? PlayerContentAccess.DailyGem : PlayerContentAccess.MainStage;
    }

    public static bool CanAccess(StageSpawnProfile profile) => profile != null && CanAccess(GetContentId(profile));

    public static bool CanAccessContents()
    {
        UserProfileManager profile = Profile;
        if (profile == null) return false;
        try { return profile.Level >= PlayerContentAccess.ContentsRequiredLevel; }
        catch (InvalidOperationException) { return false; }
    }

    public static bool CanAccess(string contentId)
    {
        UserProfileManager profile = Profile;
        if (profile == null) return PlayerContentAccess.GetRequiredLevel(contentId) <= 1;
        try { return profile.HasContentAccess(contentId); }
        catch (InvalidOperationException) { return false; } // Startup has not projected this account yet.
    }

    public static string L(string ko, string en, string ja)
    {
        string locale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
        return locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? ko
            : locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? ja : en;
    }

    public static string Name(string contentId) => contentId == PlayerContentAccess.DailyGold
        ? L("골드 던전", "GOLD DUNGEON", "ゴールドダンジョン")
        : contentId == PlayerContentAccess.DailyGem ? L("젬 던전", "GEM DUNGEON", "ジェムダンジョン")
        : contentId == PlayerContentAccess.SeasonBoss ? L("시즌 보스", "SEASON BOSS", "シーズンボス")
        : L("일반 스테이지", "STAGES", "ステージ");

    public static string Requirement(string contentId) => L(
        $"플레이어 Lv. {PlayerContentAccess.GetRequiredLevel(contentId)}에 잠금 해제",
        $"Unlocks at Player Lv. {PlayerContentAccess.GetRequiredLevel(contentId)}",
        $"プレイヤー Lv. {PlayerContentAccess.GetRequiredLevel(contentId)} で解放");

    public static void ShowLocked(string contentId) =>
        ToastMessage.Instance?.ShowPlayerLevelLocked(PlayerContentAccess.GetRequiredLevel(contentId));

    public static void OpenContent(string contentId)
    {
        UnityEngine.Object.FindFirstObjectByType<GameRuntimeResetter>()?.ResetToLobby();
        if (contentId == PlayerContentAccess.SeasonBoss)
        {
            UnityEngine.Object.FindFirstObjectByType<BottomFlushMenuControl>()?.FocusIcon(3);
            UnityEngine.Object.FindFirstObjectByType<BossContentController>(FindObjectsInactive.Include)?.Open();
            return;
        }
        UnityEngine.Object.FindFirstObjectByType<BottomFlushMenuControl>()?.FocusIcon(3);
        SelectLevel_DailyDungeon dungeon = UnityEngine.Object.FindFirstObjectByType<SelectLevel_DailyDungeon>(FindObjectsInactive.Include);
        if (contentId == PlayerContentAccess.DailyGold) dungeon?.OpenGoldDungeon();
        else if (contentId == PlayerContentAccess.DailyGem) dungeon?.OpenGemDungeon();
    }

    internal static TMP_Text Text(Transform parent, string name, string value, float size, TextAlignmentOptions alignment,
        UiTextRole role = UiTextRole.Body)
    {
        GameObject obj = new(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        TMP_Text text = obj.GetComponent<TMP_Text>();
        PlayerProgressionVisuals visuals = Resources.Load<PlayerProgressionVisuals>(PlayerProgressionVisuals.ResourcePath);
        if (visuals != null)
        {
            string locale = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en";
            TMP_FontAsset font = locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? visuals.koreanFont
                : locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ? visuals.japaneseFont : visuals.font;
            if (font != null) text.font = font;
        }
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = size * 0.68f;
        text.fontSizeMax = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.richText = false;
        UiTextStyle.SetRole(text, role).SetAlignment(alignment);
        UnityEngine.Object.FindFirstObjectByType<LocalizedFontManager>()?.ApplyFonts(obj.transform);
        return text;
    }

    internal static void Stretch(RectTransform rect, float left = 0, float right = 0, float top = 0, float bottom = 0)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top);
    }
}
