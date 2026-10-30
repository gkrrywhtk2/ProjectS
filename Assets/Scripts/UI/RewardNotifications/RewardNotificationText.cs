using System;
using System.Globalization;
using UnityEngine.Localization.Settings;

public static class RewardNotificationText
{
    public static string Get(string key, params object[] args)
    {
        string fallback = key switch
        {
            "available" => "{0} available",
            "stored" => "{0} stored · Free up space",
            "space" => "Free up space",
            "energy" => "Use energy first",
            "claim" => "Claim",
            "go" => "Go",
            "expired" => "Expired",
            _ => key
        };
        string text = fallback;
        try
        {
            if (LocalizationSettings.SelectedLocale != null)
            {
                var entry = LocalizationSettings.StringDatabase.GetTableEntry("ToastMessage", "reward_notice." + key);
                if (!string.IsNullOrWhiteSpace(entry.Entry?.LocalizedValue)) text = entry.Entry.LocalizedValue;
            }
        }
        catch (Exception) { }
        return args.Length > 0 ? string.Format(CultureInfo.InvariantCulture, text, args) : text;
    }
}
