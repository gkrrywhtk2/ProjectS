using System;
using System.Globalization;
using UnityEngine.Localization.Settings;

/// <summary>Shop copy and language-neutral numeric notation share one formatting policy.</summary>
public static class ShopLocalization
{
    public const string TableName = "Shop";

    public static string Get(string key, string fallback, params object[] arguments) =>
        FromTable(TableName, key, fallback, arguments);

    public static string Get(TraitLocalizationEntry entry, string fallback) =>
        string.IsNullOrWhiteSpace(entry.TableKey) || string.IsNullOrWhiteSpace(entry.Key)
            ? fallback : FromTable(entry.TableKey, entry.Key, fallback);

    static string FromTable(string table, string key, string fallback, params object[] arguments)
    {
        string value = fallback;
        bool smart = false;
        try
        {
            if (LocalizationSettings.SelectedLocale != null)
            {
                var result = LocalizationSettings.StringDatabase.GetTableEntry(table, key);
                if (!string.IsNullOrWhiteSpace(result.Entry?.LocalizedValue))
                { value = result.Entry.LocalizedValue; smart = result.Entry.IsSmart; }
            }
        }
        catch (Exception)
        {
            // Keep the shop usable while localization is unavailable during initialization.
        }
        if (arguments == null || arguments.Length == 0) return value;
        try { return ProjectSLocalization.Format(value, smart, ProjectSLocalization.SelectedCode, arguments); }
        catch (FormatException) { return ProjectSLocalization.Format(fallback, false, ProjectSLocalization.SelectedCode, arguments); }
    }

    public static string ResetRemaining(TimeSpan remaining)
    {
        long seconds = Math.Max(0L, (long)remaining.TotalSeconds);
        string clock = string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}",
            seconds / 3600, seconds % 3600 / 60, seconds % 60);
        return Get("shop.daily.reset_remaining", "Resets in {0}", clock);
    }
}
