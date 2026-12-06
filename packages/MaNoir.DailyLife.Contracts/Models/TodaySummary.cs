namespace MaNoir.DailyLife.Contracts.Models;

/// <summary>
/// What the "Today" home shows first: the current day and the part of the day it is.
/// </summary>
public sealed class TodaySummary
{
    /// <summary>The local date, as yyyy-MM-dd.</summary>
    public string Date { get; set; }

    /// <summary>The local time, as an ISO 8601 date and time with its offset.</summary>
    public string LocalTime { get; set; }

    /// <summary>The part of the day: night, morning, afternoon or evening.</summary>
    public string DayPart { get; set; }
}
