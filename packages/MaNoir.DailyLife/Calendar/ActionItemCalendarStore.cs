using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>
/// Keeps the calendar events as action items of type event or full day event, in the Core.
/// Todos are ignored: they are the business of <see cref="ActionItemTaskStore"/>.
/// </summary>
public sealed class ActionItemCalendarStore : ICalendarStore
{
    /// <summary>The length given to an event that has no duration.</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(1);

    private readonly ActionItemLogic _logic;
    private readonly ICurrentUser _currentUser;

    public ActionItemCalendarStore(ICurrentUser currentUser)
        : this(new ActionItemLogic(ActionItemLogic.PublishToNats), currentUser)
    {
    }

    public ActionItemCalendarStore(ActionItemLogic logic, ICurrentUser currentUser = null)
    {
        _logic = logic ?? throw new ArgumentNullException(nameof(logic));
        _currentUser = currentUser ?? AnonymousUser.Instance;
    }

    private bool CanSee(ActionItem item) => ActionItemLogic.IsVisibleTo(item.OwnerUserId, item.PrivacyLevel, _currentUser.UserId);

    private static bool IsEvent(ActionItem item) => item.Type == ActionItemType.Event || item.Type == ActionItemType.FullDayEvent;

    public async Task<List<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        List<ActionItem> items = await _logic.QueryItemsAsync(new ActionItemQuery()
        {
            DueFrom = from,
            DueTo = to
        }, cancellationToken);

        return items
            .Where(item => IsEvent(item) && item.DueDate.HasValue && item.DueDate.Value >= from && item.DueDate.Value < to)
            .Where(CanSee)
            .Select(ToEvent)
            .OrderBy(calendarEvent => calendarEvent.Start)
            .ThenBy(calendarEvent => calendarEvent.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<CalendarEvent> GetEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        ActionItem item = await _logic.GetItemAsync(eventId, cancellationToken);
        if (item == null || !IsEvent(item) || !CanSee(item))
            return null;

        return ToEvent(item);
    }

    public async Task SaveEventAsync(CalendarEvent calendarEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(calendarEvent);

        ActionItem item = await _logic.GetItemAsync(calendarEvent.Id, cancellationToken) ?? new ActionItem()
        {
            Id = calendarEvent.Id,
            PrivacyLevel = ActionPrivacyLevel.SharedWithUsers
        };

        item.Type = calendarEvent.AllDay ? ActionItemType.FullDayEvent : ActionItemType.Event;
        item.Label = calendarEvent.Title;
        item.Description = calendarEvent.Notes;
        item.DueDate = calendarEvent.Start;
        item.Duration = calendarEvent.End - calendarEvent.Start;
        item.OwnerUserId = string.IsNullOrWhiteSpace(calendarEvent.OwnerUserId) ? null : calendarEvent.OwnerUserId.Trim();
        item.PrivacyLevel = calendarEvent.Private
            ? ActionPrivacyLevel.Private
            : item.PrivacyLevel == ActionPrivacyLevel.Private ? ActionPrivacyLevel.SharedWithUsers : item.PrivacyLevel;
        item.Origin = item.Origin ?? "dailylife";
        item.Status = EventExtensions.ToItemStatus(calendarEvent.Status);
        EventExtensions.SetParticipants(item, calendarEvent.Participants);
        EventExtensions.SetAutomation(item, calendarEvent.Automation);
        ScheduleExtensions.SetRecurrence(item, calendarEvent.Recurrence);
        ScheduleExtensions.SetReminders(item, calendarEvent.Reminders);

        await _logic.UpsertItemAsync(item, cancellationToken);
    }

    public async Task<bool> DeleteEventAsync(string eventId, CancellationToken cancellationToken = default)
    {
        ActionItem item = await _logic.GetItemAsync(eventId, cancellationToken);
        if (item == null || !IsEvent(item) || !CanSee(item))
            return false;

        return await _logic.DeleteItemAsync(eventId, cancellationToken);
    }

    public static CalendarEvent ToEvent(ActionItem item)
    {
        DateTimeOffset start = item.DueDate ?? default;
        bool allDay = item.Type == ActionItemType.FullDayEvent;
        TimeSpan duration = item.Duration ?? (allDay ? TimeSpan.FromDays(1) : DefaultDuration);

        return new CalendarEvent()
        {
            Id = item.Id,
            Title = item.Label,
            Notes = item.Description,
            AllDay = allDay,
            Start = start,
            End = start + duration,
            OwnerUserId = item.OwnerUserId,
            Private = item.PrivacyLevel == ActionPrivacyLevel.Private,
            Recurrence = ScheduleExtensions.GetRecurrence(item),
            Reminders = ScheduleExtensions.GetReminders(item),
            Status = EventExtensions.StatusOf(item),
            Participants = EventExtensions.GetParticipants(item),
            Automation = EventExtensions.GetAutomation(item),
            ExternalId = item.ExternalRefs?.FirstOrDefault()?.ItemId,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt
        };
    }
}
