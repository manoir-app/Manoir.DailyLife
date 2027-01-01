using System;
using System.Collections.Generic;

namespace MaNoir.DailyLife.Contracts.Models;

/// <summary>The category of a task list.</summary>
public static class TaskCategories
{
    public const string Groceries = "groceries";
    public const string Work = "work";
    public const string Personal = "personal";

    public static readonly IReadOnlyList<string> All = [Groceries, Work, Personal];
}

/// <summary>Where a list and its tasks come from.</summary>
public static class TaskSources
{
    public const string Local = "local";
    public const string AzureDevOps = "azure_devops";
    public const string HomeAssistant = "home_assistant";
}

/// <summary>The group a task is shown in: urgent first, then overdue, then the rest.</summary>
public static class TaskBuckets
{
    public const string Urgent = "urgent";
    public const string Overdue = "overdue";
    public const string Todo = "todo";
    public const string Done = "done";
}

/// <summary>The open and completed values of <see cref="TaskItem.Status"/>.</summary>
public static class TaskStatuses
{
    public const string Open = "open";
    public const string Completed = "completed";
}

/// <summary>A list of tasks, such as the groceries or the work of the week.</summary>
public sealed class TaskList
{
    public string Id { get; set; }

    public string Name { get; set; }

    /// <summary>One of <see cref="TaskCategories"/>.</summary>
    public string Category { get; set; }

    /// <summary>One of <see cref="TaskSources"/>.</summary>
    public string Source { get; set; } = TaskSources.Local;

    public int Position { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A task of a list.</summary>
public sealed class TaskItem
{
    public string Id { get; set; }

    public string ListId { get; set; }

    public string Title { get; set; }

    public string Notes { get; set; }

    /// <summary>One of <see cref="TaskStatuses"/>.</summary>
    public string Status { get; set; } = TaskStatuses.Open;

    public bool Urgent { get; set; }

    /// <summary>The Core user the task belongs to, or null for the household.</summary>
    public string OwnerUserId { get; set; }

    /// <summary>A private task is only visible to its owner.</summary>
    public bool Private { get; set; }

    /// <summary>When set, completing the task brings it back at its next date. It needs a due date.</summary>
    public List<RecurrenceRule> Recurrence { get; set; } = [];

    public List<ReminderRule> Reminders { get; set; } = [];

    /// <summary>The due date, as yyyy-MM-dd, or null.</summary>
    public string DueDate { get; set; }

    public int Position { get; set; }

    /// <summary>The identifier of the task in the external source, for a synchronised list.</summary>
    public string ExternalId { get; set; }

    public string ExternalUrl { get; set; }

    /// <summary>What the source says about the task, for example "Bug · Priority 1 · Active". Read only.</summary>
    public string Detail { get; set; }

    /// <summary>The type of the task in its source, for example the work item type. Read only.</summary>
    public string ExternalType { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A task with what the screens need to show it: its list, its group and whether it is late.</summary>
public sealed class TaskView
{
    public TaskItem Task { get; set; }

    public string ListName { get; set; }

    public string Category { get; set; }

    public string Source { get; set; }

    /// <summary>One of <see cref="TaskBuckets"/>.</summary>
    public string Bucket { get; set; }

    public bool Overdue { get; set; }
}

/// <summary>How many open tasks there are, of which urgent and overdue ones.</summary>
public sealed class TaskCounts
{
    public int Open { get; set; }

    public int Urgent { get; set; }

    public int Overdue { get; set; }
}

/// <summary>A list with its counters.</summary>
public sealed class TaskListSummary
{
    public TaskList List { get; set; }

    public TaskCounts Counts { get; set; } = new TaskCounts();
}

/// <summary>What the "Today" home shows for tasks: the open tasks in their display order.</summary>
public sealed class TasksOverview
{
    /// <summary>The local date used to decide what is overdue, as yyyy-MM-dd.</summary>
    public string Today { get; set; }

    public TaskCounts Counts { get; set; } = new TaskCounts();

    /// <summary>Urgent tasks, then overdue ones, then the others. Completed tasks are not included.</summary>
    public List<TaskView> Tasks { get; set; } = [];
}

public sealed class CreateTaskListRequest
{
    public string Name { get; set; }

    /// <summary>One of <see cref="TaskCategories"/>. Defaults to personal.</summary>
    public string Category { get; set; }
}

public sealed class UpdateTaskListRequest
{
    public string Name { get; set; }

    public string Category { get; set; }
}

public sealed class CreateTaskRequest
{
    public string Title { get; set; }

    public string Notes { get; set; }

    public bool Urgent { get; set; }

    /// <summary>yyyy-MM-dd, or null.</summary>
    public string DueDate { get; set; }

    /// <summary>The owner of the task. Defaults to the caller, unless <see cref="Household"/> is set.</summary>
    public string OwnerUserId { get; set; }

    /// <summary>Creates a task that belongs to the household, with no owner.</summary>
    public bool Household { get; set; }

    /// <summary>Makes the task visible to its owner only. A private task cannot be a household task.</summary>
    public bool Private { get; set; }

    public List<RecurrenceRule> Recurrence { get; set; }

    public List<ReminderRule> Reminders { get; set; }
}

/// <summary>A partial update: only the fields that are present change.</summary>
public sealed class UpdateTaskRequest
{
    public string Title { get; set; }

    public string Notes { get; set; }

    public bool? Urgent { get; set; }

    public bool? Completed { get; set; }

    /// <summary>yyyy-MM-dd. Set <see cref="ClearDueDate"/> to remove the due date.</summary>
    public string DueDate { get; set; }

    public bool ClearDueDate { get; set; }

    /// <summary>Gives the task to another user.</summary>
    public string OwnerUserId { get; set; }

    /// <summary>Gives the task back to the household.</summary>
    public bool ClearOwner { get; set; }

    public bool? Private { get; set; }

    /// <summary>Replaces the rules when present. An empty list removes them.</summary>
    public List<RecurrenceRule> Recurrence { get; set; }

    /// <summary>Replaces the reminders when present. An empty list removes them.</summary>
    public List<ReminderRule> Reminders { get; set; }
}
