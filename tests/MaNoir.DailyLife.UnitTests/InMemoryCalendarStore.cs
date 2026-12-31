using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

internal sealed class InMemoryCalendarStore : ICalendarStore
{
    private readonly Dictionary<string, CalendarEvent> _events = [];

    public Task<List<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
        => Task.FromResult(_events.Values.Where(item => item.Start >= from && item.Start < to).ToList());

    public Task<CalendarEvent> GetEventAsync(string eventId, CancellationToken cancellationToken = default)
        => Task.FromResult(_events.GetValueOrDefault(eventId));

    public Task SaveEventAsync(CalendarEvent calendarEvent, CancellationToken cancellationToken = default)
    {
        _events[calendarEvent.Id] = calendarEvent;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteEventAsync(string eventId, CancellationToken cancellationToken = default)
        => Task.FromResult(_events.Remove(eventId));
}
