using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>Where the calendar events are kept.</summary>
public interface ICalendarStore
{
    /// <summary>The events that start between <paramref name="from"/> (included) and <paramref name="to"/> (excluded).</summary>
    Task<List<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    Task<CalendarEvent> GetEventAsync(string eventId, CancellationToken cancellationToken = default);

    Task SaveEventAsync(CalendarEvent calendarEvent, CancellationToken cancellationToken = default);

    Task<bool> DeleteEventAsync(string eventId, CancellationToken cancellationToken = default);
}
