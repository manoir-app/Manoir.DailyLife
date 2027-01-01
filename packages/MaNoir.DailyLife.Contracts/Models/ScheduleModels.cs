using System;
using System.Collections.Generic;

namespace MaNoir.DailyLife.Contracts.Models;

/// <summary>How a <see cref="RecurrenceRule"/> is written.</summary>
public static class RecurrenceKinds
{
    /// <summary>A cron expression with seconds (six fields), read in the local time zone of the installation.</summary>
    public const string Cron = "cron";

    /// <summary>A time span such as <c>7.00:00:00</c> (every seven days), added to the previous occurrence.</summary>
    public const string Interval = "interval";

    public static readonly IReadOnlyList<string> All = [Cron, Interval];
}

/// <summary>What a <see cref="ReminderRule"/> does when it is due.</summary>
public static class ReminderKinds
{
    /// <summary>A message shown by the house on the day of the reminder. It is read through the reminders API.</summary>
    public const string Greeting = "greeting";

    /// <summary>A new task created in a list when the reminder is due.</summary>
    public const string Todo = "todo";

    public static readonly IReadOnlyList<string> All = [Greeting, Todo];
}

/// <summary>Makes a task or an event come back: an item can have several rules, the nearest next date wins.</summary>
public sealed class RecurrenceRule
{
    /// <summary>One of <see cref="RecurrenceKinds"/>.</summary>
    public string Kind { get; set; }

    public string Expression { get; set; }
}

/// <summary>Something to do or to say around the due date of a task or the start of an event.</summary>
public sealed class ReminderRule
{
    /// <summary>One of <see cref="ReminderKinds"/>.</summary>
    public string Kind { get; set; }

    /// <summary>When the reminder is due, relative to the due date, as a time span. Negative is before. Defaults to zero.</summary>
    public string Offset { get; set; }

    /// <summary>The Core users concerned. A todo reminder creates one task for each of them.</summary>
    public List<string> UserIds { get; set; } = [];

    /// <summary>The list that receives the task of a todo reminder. Defaults to the household list.</summary>
    public string ListId { get; set; }

    public string Label { get; set; }

    public string Description { get; set; }
}

/// <summary>A reminder that falls on a given day.</summary>
public sealed class DueReminder
{
    public string ItemId { get; set; }

    public string ItemTitle { get; set; }

    /// <summary>One of <see cref="ReminderKinds"/>.</summary>
    public string Kind { get; set; }

    /// <summary>The moment the reminder is due, in UTC.</summary>
    public DateTimeOffset At { get; set; }

    public string Label { get; set; }

    public string Description { get; set; }

    public List<string> UserIds { get; set; } = [];
}
