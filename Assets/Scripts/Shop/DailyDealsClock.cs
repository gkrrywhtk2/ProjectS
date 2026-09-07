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
}
