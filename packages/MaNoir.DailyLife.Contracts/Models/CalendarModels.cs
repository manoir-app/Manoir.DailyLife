using System;
using System.Collections.Generic;

namespace MaNoir.DailyLife.Contracts.Models;

/// <summary>An event of the household calendar, kept in the Core as an action item of type event.</summary>
public sealed class CalendarEvent
{
    public string Id { get; set; }

    public string Title { get; set; }

    public string Notes { get; set; }

    /// <summary>True for an event that lasts whole days: <see cref="Start"/> is then midnight UTC of the first day.</summary>
    public bool AllDay { get; set; }

    /// <summary>The start, in UTC.</summary>
    public DateTimeOffset Start { get; set; }

    /// <summary>The end, in UTC. For an all day event, midnight UTC after its last day.</summary>
    public DateTimeOffset End { get; set; }

    /// <summary>The Core user the event belongs to, or null for the household.</summary>
    public string OwnerUserId { get; set; }

    public bool Private { get; set; }

    /// <summary>When set, the event comes back after it has taken place.</summary>
    public List<RecurrenceRule> Recurrence { get; set; } = [];

    public List<ReminderRule> Reminders { get; set; } = [];

    /// <summary>One of <see cref="EventStatuses"/>.</summary>
    public string Status { get; set; } = EventStatuses.Planned;

    public List<EventParticipant> Participants { get; set; } = [];

    public EventAutomation Automation { get; set; } = new EventAutomation();

    public string ExternalId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CreateCalendarEventRequest
{
    public string Title { get; set; }

    public string Notes { get; set; }

    public bool AllDay { get; set; }

    /// <summary>The start. For an all day event only the date counts, in the local time zone of the installation.</summary>
    public DateTimeOffset Start { get; set; }

    /// <summary>The end. Defaults to one hour after the start, or to the last day of an all day event.</summary>
    public DateTimeOffset? End { get; set; }

    public string OwnerUserId { get; set; }

    public bool Household { get; set; }

    public bool Private { get; set; }

    public List<RecurrenceRule> Recurrence { get; set; }

    public List<ReminderRule> Reminders { get; set; }

    public List<EventParticipant> Participants { get; set; }

    public EventAutomation Automation { get; set; }
}

/// <summary>A partial update: only the fields that are present change.</summary>
public sealed class UpdateCalendarEventRequest
{
    public string Title { get; set; }

    public string Notes { get; set; }

    public bool? AllDay { get; set; }

    public DateTimeOffset? Start { get; set; }

    public DateTimeOffset? End { get; set; }

    public string OwnerUserId { get; set; }

    public bool ClearOwner { get; set; }

    public bool? Private { get; set; }

    /// <summary>Replaces the rules when present. An empty list removes them.</summary>
    public List<RecurrenceRule> Recurrence { get; set; }

    /// <summary>Replaces the reminders when present. An empty list removes them.</summary>
    public List<ReminderRule> Reminders { get; set; }

    /// <summary>Replaces the participants when present. An empty list removes them.</summary>
    public List<EventParticipant> Participants { get; set; }

    /// <summary>Replaces the automation when present.</summary>
    public EventAutomation Automation { get; set; }
}

/// <summary>The events of a day or of a period, in chronological order.</summary>
public sealed class CalendarAgenda
{
    public string From { get; set; }

    public string To { get; set; }

    public List<CalendarEvent> Events { get; set; } = [];
}

/// <summary>The progress of an event: planned, then in progress between its start and its end, then done.</summary>
public static class EventStatuses
{
    public const string Planned = "planned";
    public const string InProgress = "in_progress";
    public const string Done = "done";
}

/// <summary>Someone who takes part in an event: a Core user, or a guest known by name or email.</summary>
public sealed class EventParticipant
{
    /// <summary>The Core user id. Empty for a guest.</summary>
    public string UserId { get; set; }

    public string GuestName { get; set; }

    public string GuestEmail { get; set; }

    /// <summary>When true, the presence of this person follows the event: present at home when it starts, away when it ends.</summary>
    public bool UpdatePresence { get; set; }
}

/// <summary>What the house does when an event starts and ends. The scenarios belong to the home automation domain.</summary>
public sealed class EventAutomation
{
    public string ScenarioOnStart { get; set; }

    public string ScenarioOnEnd { get; set; }

    /// <summary>When true, the event starts and ends by itself at its start and end times.</summary>
    public bool AutoActivate { get; set; }
}
