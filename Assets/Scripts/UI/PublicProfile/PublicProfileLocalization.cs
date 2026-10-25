using System;
using System.Globalization;
using UnityEngine.Localization.Settings;

/// <summary>Uses the same Unity String Database as the hero, rune and mailbox screens.</summary>
public static class PublicProfileLocalization
{
    public const string TableName = "PublicProfile";

    public static string Get(string key, string fallback, params object[] arguments) =>
        FromTable(TableName, key, fallback, arguments);

    public static string FromTable(string table, string key, string fallback, params object[] arguments)
    {
        string value = fallback;
        try
        {
            var result = LocalizationSettings.StringDatabase.GetTableEntry(table, key);
            if (!string.IsNullOrWhiteSpace(result.Entry?.LocalizedValue)) value = result.Entry.LocalizedValue;
        }
        catch (Exception)
        {
            // A missing/unloaded table must not prevent the profile from closing or rendering.
        }
        if (arguments == null || arguments.Length == 0) return value;
        try { return string.Format(CultureInfo.CurrentCulture, value, arguments); }
        catch (FormatException) { return string.Format(CultureInfo.CurrentCulture, fallback, arguments); }
    }

    public static string HeroRank(HeroData.Rank rank) => rank switch
    {
        HeroData.Rank.Normal => FromTable("Stage", "select.normal", "Normal"),
        HeroData.Rank.Rare => FromTable("Stage", "select.rare", "Rare"),
        HeroData.Rank.Epic => FromTable("Stage", "select.epic", "Epic"),
        _ => FromTable("Stage", "select.legend", "Legendary")
    };
}
