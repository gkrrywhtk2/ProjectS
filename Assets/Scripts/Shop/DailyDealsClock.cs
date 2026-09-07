using System;
using System.Globalization;

public interface IDailyDealsTimeProvider
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemDailyDealsTimeProvider : IDailyDealsTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public static class DailyDealsCalendar
{
    public static readonly TimeSpan KoreanStandardTimeOffset = TimeSpan.FromHours(9);

    public static DateTimeOffset ToKoreanTime(DateTimeOffset utcNow)
    {
        return utcNow.ToUniversalTime().ToOffset(KoreanStandardTimeOffset);
    }

    public static string GetDayKey(DateTimeOffset utcNow)
    {
        return ToKoreanTime(utcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Returns the upcoming daily-deals reset moment: the next midnight in Korea Standard Time.
    /// The input remains UTC so a future server-backed time provider can use the same API.
    /// </summary>
    public static DateTimeOffset GetNextResetTime(DateTimeOffset utcNow)
    {
        DateTimeOffset koreanNow = ToKoreanTime(utcNow);
        DateTimeOffset todayMidnight = new DateTimeOffset(
            koreanNow.Year,
            koreanNow.Month,
            koreanNow.Day,
            0,
            0,
            0,
            KoreanStandardTimeOffset);

        return todayMidnight.AddDays(1);
    }

    public static TimeSpan GetTimeUntilNextReset(DateTimeOffset utcNow)
    {
        return GetNextResetTime(utcNow) - ToKoreanTime(utcNow);
    }
}
