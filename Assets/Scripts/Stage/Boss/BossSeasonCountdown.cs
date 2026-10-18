using System;
using System.Globalization;

/// <summary>Formats the shared season deadline independently of battle time and time scale.</summary>
public static class BossSeasonCountdown
{
    public static string Format(long endsAt, double serverNow, string locale)
    {
        if (endsAt <= 0 || serverNow <= 0 || double.IsNaN(serverNow) || double.IsInfinity(serverNow))
            return "--";
        return Format(DateTimeOffset.FromUnixTimeSeconds(endsAt).ToString("O"),
            DateTimeOffset.FromUnixTimeMilliseconds((long)(serverNow * 1000)), locale);
    }

    public static string Format(string seasonEndsAt, DateTimeOffset utcNow, string locale)
    {
        if (!DateTimeOffset.TryParse(seasonEndsAt, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out DateTimeOffset endUtc))
            return "--";

        TimeSpan remaining = endUtc - utcNow;
        bool korean = locale?.StartsWith("ko", StringComparison.OrdinalIgnoreCase) == true;
        bool japanese = locale?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) == true;
        if (remaining <= TimeSpan.Zero)
            return korean ? "시즌 종료" : japanese ? "シーズン終了" : "SEASON ENDED";

        // Keep the final partial second visible instead of showing zero before the deadline.
        remaining = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        string dayUnit = korean ? "일" : japanese ? "日" : "d";
        return string.Format(CultureInfo.InvariantCulture, "{0}{1} {2:00}:{3:00}:{4:00}",
            remaining.Days, dayUnit, remaining.Hours, remaining.Minutes, remaining.Seconds);
    }
}
