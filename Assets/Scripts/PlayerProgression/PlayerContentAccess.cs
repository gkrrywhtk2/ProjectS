using System;
using System.Collections.Generic;

public static class PlayerContentAccess
{
    public const string MainStage = "main_stage";
    public const string DailyGold = "daily_gold";
    public const string DailyGem = "daily_gem";
    public const string SeasonBoss = "season_boss";
    public const int ContentsRequiredLevel = 2;
    static readonly string[] contentIds = { MainStage, DailyGold, DailyGem, SeasonBoss };

    public static int GetRequiredLevel(string contentId) => contentId switch
    {
        MainStage => 1, DailyGold or DailyGem => ContentsRequiredLevel, SeasonBoss => 5,
        _ => int.MaxValue
    };

    public static bool IsUnlocked(string contentId, int level,
        IEnumerable<string> granted = null)
    {
        int required = GetRequiredLevel(contentId);
        if (required == int.MaxValue) return false;
        if (level >= required) return true;
        if (granted != null)
            foreach (string id in granted)
                if (string.Equals(id, contentId, StringComparison.Ordinal)) return true;
        return false;
    }

    public static string GetNextLockedContent(int level, IEnumerable<string> granted = null)
    {
        foreach (string id in contentIds)
            if (!IsUnlocked(id, level, granted)) return id;
        return null;
    }

    public static string[] GetNewlyUnlockedContentIds(int before, int after,
        IEnumerable<string> granted = null)
    {
        List<string> result = new();
        foreach (string id in contentIds)
            if (!IsUnlocked(id, before, granted) && IsUnlocked(id, after, granted)) result.Add(id);
        return result.ToArray();
    }

    public static int GetSkillRequiredLevel(int skillId) => skillId switch
    {
        0 or 1 or 3 or 4 or 5 or 6 => 1,
        9 => 3, 7 => 5, 8 => 7, 10 => 10,
        _ => int.MaxValue
    };

    public static bool IsSkillReleased(int skillId) => GetSkillRequiredLevel(skillId) != int.MaxValue;
}
