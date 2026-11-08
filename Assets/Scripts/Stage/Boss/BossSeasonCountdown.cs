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
        if (remaining <= TimeSpan.Zero)
            return ProjectSLocalization.RuntimeForLocale("boss.season_ended", locale);

        // Keep the final partial second visible instead of showing zero before the deadline.
        remaining = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        return ProjectSLocalization.RuntimeForLocale("boss.season_countdown", locale,
            remaining.Days, remaining.Hours, remaining.Minutes, remaining.Seconds);
    }
}
