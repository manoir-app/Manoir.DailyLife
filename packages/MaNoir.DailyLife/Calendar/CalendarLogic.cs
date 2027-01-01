using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>The calendar events of the household: creation, update and the agenda of a period.</summary>
public sealed class CalendarLogic
{
    public const int MaxTitleLength = 300;
    public const int MaxAgendaDays = 366;
    private const string DateFormat = "yyyy-MM-dd";

    private readonly ICalendarStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUser _currentUser;

    public CalendarLogic(ICalendarStore store, ICurrentUser currentUser = null)
        : this(store, TimeProvider.System, currentUser)
    {
    }

    public CalendarLogic(ICalendarStore store, TimeProvider timeProvider, ICurrentUser currentUser = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _currentUser = currentUser ?? AnonymousUser.Instance;
    }

    private DateTimeOffset Now => _timeProvider.GetUtcNow();

    private TimeZoneInfo Zone => _timeProvider.LocalTimeZone;

    /// <summary>
    /// The events of the days from <paramref name="from"/> to <paramref name="to"/> included, as yyyy-MM-dd, in the local time zone
    /// of the installation. Both default to today. An all day event belongs to every day it covers.
    /// </summary>
    public async Task<CalendarAgenda> GetAgendaAsync(string from = null, string to = null, CancellationToken cancellationToken = default)
    {
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        DateOnly first = string.IsNullOrWhiteSpace(from) ? today : ParseDate(from);
        DateOnly last = string.IsNullOrWhiteSpace(to) ? first : ParseDate(to);
        if (last < first)
            throw new TaskValidationException("The end of the period is before its start.");
        if (last.DayNumber - first.DayNumber >= MaxAgendaDays)
            throw new TaskValidationException("The period is too long.");

        DateTimeOffset windowStart = StartOfLocalDay(first);
        DateTimeOffset windowEnd = StartOfLocalDay(last.AddDays(1));
        DateTimeOffset firstUtcMidnight = UtcMidnight(first);
        DateTimeOffset lastUtcMidnight = UtcMidnight(last.AddDays(1));

        // The store is queried on a wider window, as all day events are kept at midnight UTC and not at local midnight.
        // An event that started before the period and runs into it is found by looking back over the longest agenda.
        DateTimeOffset queryFrom = Min(windowStart, firstUtcMidnight).AddDays(-MaxAgendaDays);
        DateTimeOffset queryTo = Max(windowEnd, lastUtcMidnight);
        List<CalendarEvent> events = await _store.GetEventsAsync(queryFrom, queryTo, cancellationToken);

        return new CalendarAgenda()
        {
            From = first.ToString(DateFormat, CultureInfo.InvariantCulture),
            To = last.ToString(DateFormat, CultureInfo.InvariantCulture),
            Events = events
                .Where(calendarEvent => calendarEvent.AllDay
                    ? calendarEvent.Start < lastUtcMidnight && calendarEvent.End > firstUtcMidnight
                    : calendarEvent.Start < windowEnd && calendarEvent.End > windowStart || calendarEvent.Start >= windowStart && calendarEvent.Start < windowEnd)
                .OrderBy(calendarEvent => calendarEvent.Start)
                .ThenBy(calendarEvent => calendarEvent.Title, StringComparer.CurrentCultureIgnoreCase)
                .ToList()
        };
    }

    public async Task<CalendarEvent> CreateEventAsync(CreateCalendarEventRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        string title = CleanTitle(request.Title);
        string owner = ResolveOwner(request.OwnerUserId, request.Household, request.Private);

        (DateTimeOffset start, DateTimeOffset end) = request.AllDay
            ? AllDayRange(request.Start, request.End)
            : TimedRange(request.Start, request.End);

        CalendarEvent calendarEvent = new CalendarEvent()
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = title,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            AllDay = request.AllDay,
            Start = start,
            End = end,
            OwnerUserId = owner,
            Private = request.Private,
            Recurrence = ScheduleValidation.CleanRecurrence(request.Recurrence),
            Reminders = ScheduleValidation.CleanReminders(request.Reminders),
            Participants = CleanParticipants(request.Participants),
            Automation = CleanAutomation(request.Automation),
            CreatedAt = Now,
            UpdatedAt = Now
        };

        await _store.SaveEventAsync(calendarEvent, cancellationToken);
        return calendarEvent;
    }

    public async Task<CalendarEvent> UpdateEventAsync(string eventId, UpdateCalendarEventRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        CalendarEvent calendarEvent = await _store.GetEventAsync(eventId, cancellationToken) ?? throw new TaskNotFoundException("The event does not exist.");

        if (request.Title != null) calendarEvent.Title = CleanTitle(request.Title);
        if (request.Notes != null) calendarEvent.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        if (request.ClearOwner) calendarEvent.OwnerUserId = null;
        else if (!string.IsNullOrWhiteSpace(request.OwnerUserId)) calendarEvent.OwnerUserId = request.OwnerUserId.Trim();
        if (request.Private.HasValue) calendarEvent.Private = request.Private.Value;
        if (request.Recurrence != null) calendarEvent.Recurrence = ScheduleValidation.CleanRecurrence(request.Recurrence);
        if (request.Reminders != null) calendarEvent.Reminders = ScheduleValidation.CleanReminders(request.Reminders);
        if (request.Participants != null) calendarEvent.Participants = CleanParticipants(request.Participants);
        if (request.Automation != null) calendarEvent.Automation = CleanAutomation(request.Automation);
        if (calendarEvent.Private && string.IsNullOrWhiteSpace(calendarEvent.OwnerUserId))
            throw new TaskValidationException("A private event needs an owner.");

        bool wasAllDay = calendarEvent.AllDay;
        bool allDay = request.AllDay ?? wasAllDay;
        if (request.Start.HasValue || request.End.HasValue || allDay != wasAllDay)
        {
            if (allDay)
            {
                DateOnly firstDay = request.Start.HasValue ? LocalDay(request.Start.Value)
                    : wasAllDay ? DateOnly.FromDateTime(calendarEvent.Start.UtcDateTime) : LocalDay(calendarEvent.Start);
                int days = wasAllDay ? Math.Max(1, (int)(calendarEvent.End - calendarEvent.Start).TotalDays) : 1;
                DateOnly lastDay = request.End.HasValue ? LocalDay(request.End.Value) : firstDay.AddDays(days - 1);
                if (lastDay < firstDay)
                    throw new TaskValidationException("The event ends before it starts.");
                calendarEvent.Start = UtcMidnight(firstDay);
                calendarEvent.End = UtcMidnight(lastDay.AddDays(1));
            }
            else
            {
                DateTimeOffset start = request.Start?.ToUniversalTime()
                    ?? (wasAllDay ? StartOfLocalDay(DateOnly.FromDateTime(calendarEvent.Start.UtcDateTime)).ToUniversalTime() : calendarEvent.Start);
                TimeSpan duration = wasAllDay ? ActionItemCalendarStore.DefaultDuration : calendarEvent.End - calendarEvent.Start;
                (calendarEvent.Start, calendarEvent.End) = TimedRange(start, request.End ?? start + duration);
            }

            calendarEvent.AllDay = allDay;
        }

        calendarEvent.UpdatedAt = Now;
        await _store.SaveEventAsync(calendarEvent, cancellationToken);
        return calendarEvent;
    }

    public async Task DeleteEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        if (!await _store.DeleteEventAsync(eventId, cancellationToken))
            throw new TaskNotFoundException("The event does not exist.");
    }

    // --- Helpers -------------------------------------------------------------------------

    private string ResolveOwner(string requestedOwner, bool household, bool isPrivate)
    {
        if (household && isPrivate)
            throw new TaskValidationException("A private event cannot belong to the household.");

        string owner = household ? null : string.IsNullOrWhiteSpace(requestedOwner) ? _currentUser.UserId : requestedOwner.Trim();
        if (isPrivate)
        {
            if (string.IsNullOrWhiteSpace(_currentUser.UserId))
                throw new TaskValidationException("A private event needs a signed-in user.");
            if (!string.Equals(owner, _currentUser.UserId, StringComparison.OrdinalIgnoreCase))
                throw new TaskValidationException("A private event can only belong to the caller.");
        }

        return string.IsNullOrWhiteSpace(owner) ? null : owner;
    }

    private (DateTimeOffset Start, DateTimeOffset End) TimedRange(DateTimeOffset start, DateTimeOffset? end)
    {
        DateTimeOffset utcStart = start.ToUniversalTime();
        DateTimeOffset utcEnd = end?.ToUniversalTime() ?? utcStart + ActionItemCalendarStore.DefaultDuration;
        if (utcEnd < utcStart)
            throw new TaskValidationException("The event ends before it starts.");
        return (utcStart, utcEnd);
    }

    /// <summary>An all day event runs from the local day of its start to the end of the local day of its end, kept at midnight UTC.</summary>
    private (DateTimeOffset Start, DateTimeOffset End) AllDayRange(DateTimeOffset start, DateTimeOffset? end)
    {
        DateOnly firstDay = LocalDay(start);
        DateOnly lastDay = end.HasValue ? LocalDay(end.Value) : firstDay;
        if (lastDay < firstDay)
            throw new TaskValidationException("The event ends before it starts.");
        return (UtcMidnight(firstDay), UtcMidnight(lastDay.AddDays(1)));
    }

    private DateOnly LocalDay(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, Zone).DateTime);

    private DateTimeOffset StartOfLocalDay(DateOnly day)
    {
        DateTime local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }

    private static DateTimeOffset UtcMidnight(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateOnly ParseDate(string value)
    {
        if (!DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            throw new TaskValidationException("A date must be yyyy-MM-dd.");
        return date;
    }

    public const int MaxParticipants = 50;

    private static List<EventParticipant> CleanParticipants(IEnumerable<EventParticipant> participants)
    {
        List<EventParticipant> list = (participants ?? []).ToList();
        if (list.Count > MaxParticipants)
            throw new TaskValidationException("There are too many participants.");

        List<EventParticipant> cleaned = [];
        foreach (EventParticipant participant in list)
        {
            string key = participant == null ? null : EventExtensions.KeyOf(participant);
            if (key == null)
                throw new TaskValidationException("A participant needs a user, or a guest name or email.");
            if (!string.IsNullOrWhiteSpace(participant.GuestEmail) && !participant.GuestEmail.Contains('@'))
                throw new TaskValidationException("The email of a guest is not valid.");
            if (cleaned.Any(other => EventExtensions.KeyOf(other) == key))
                continue;

            cleaned.Add(new EventParticipant()
            {
                UserId = participant.UserId?.Trim(),
                GuestName = participant.GuestName?.Trim(),
                GuestEmail = participant.GuestEmail?.Trim(),
                UpdatePresence = participant.UpdatePresence
            });
        }

        return cleaned;
    }

    private static EventAutomation CleanAutomation(EventAutomation automation) => new()
    {
        ScenarioOnStart = string.IsNullOrWhiteSpace(automation?.ScenarioOnStart) ? null : automation.ScenarioOnStart.Trim(),
        ScenarioOnEnd = string.IsNullOrWhiteSpace(automation?.ScenarioOnEnd) ? null : automation.ScenarioOnEnd.Trim(),
        AutoActivate = automation?.AutoActivate == true
    };

    private static string CleanTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new TaskValidationException("The title is required.");
        string trimmed = title.Trim();
        if (trimmed.Length > MaxTitleLength) throw new TaskValidationException("The title is too long.");
        return trimmed;
    }
}
