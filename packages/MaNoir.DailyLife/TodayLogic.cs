using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Globalization;

namespace MaNoir.DailyLife;

public sealed class TodayLogic
{
    private readonly TimeProvider _timeProvider;

    public TodayLogic()
        : this(TimeProvider.System)
    {
    }

    public TodayLogic(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>The current day, in the local time zone of the installation.</summary>
    public TodaySummary GetSummary()
    {
        DateTimeOffset now = _timeProvider.GetLocalNow();
        return new TodaySummary()
        {
            Date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            LocalTime = now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
            DayPart = GetDayPart(now.TimeOfDay)
        };
    }

    /// <summary>Night before 6:00, morning until 12:00, afternoon until 18:00, evening until 22:00, night after.</summary>
    public static string GetDayPart(TimeSpan timeOfDay)
    {
        return timeOfDay.Hours switch
        {
            < 6 => DayParts.Night,
            < 12 => DayParts.Morning,
            < 18 => DayParts.Afternoon,
            < 22 => DayParts.Evening,
            _ => DayParts.Night
        };
    }
}

public static class DayParts
{
    public const string Night = "night";
    public const string Morning = "morning";
    public const string Afternoon = "afternoon";
    public const string Evening = "evening";
}
