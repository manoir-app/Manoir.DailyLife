using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MaNoir.DailyLife.Tasks;

/// <summary>The rules that decide in which group a task is shown, and in which order.</summary>
public static class TaskOrdering
{
    public const string DateFormat = "yyyy-MM-dd";

    public static bool TryParseDate(string value, out DateOnly date)
    {
        return DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>An open task whose due date is before today.</summary>
    public static bool IsOverdue(TaskItem task, DateOnly today)
    {
        return task.Status == TaskStatuses.Open && TryParseDate(task.DueDate, out DateOnly due) && due < today;
    }

    public static string BucketOf(TaskItem task, DateOnly today)
    {
        if (task.Status == TaskStatuses.Completed) return TaskBuckets.Done;
        if (task.Urgent) return TaskBuckets.Urgent;
        return IsOverdue(task, today) ? TaskBuckets.Overdue : TaskBuckets.Todo;
    }

    private static int Rank(string bucket)
    {
        return bucket switch
        {
            TaskBuckets.Urgent => 0,
            TaskBuckets.Overdue => 1,
            TaskBuckets.Todo => 2,
            _ => 3
        };
    }

    /// <summary>Urgent, then overdue, then the rest. In each group the nearest due date comes first.</summary>
    public static List<TaskItem> Sort(IEnumerable<TaskItem> tasks, DateOnly today)
    {
        return tasks
            .OrderBy(task => Rank(BucketOf(task, today)))
            .ThenBy(task => task.Status == TaskStatuses.Open && TryParseDate(task.DueDate, out DateOnly due) ? due : DateOnly.MaxValue)
            .ThenByDescending(task => task.CompletedAt ?? DateTimeOffset.MinValue)
            .ThenBy(task => task.Position)
            .ThenBy(task => task.CreatedAt)
            .ThenBy(task => task.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static TaskCounts CountsOf(IEnumerable<TaskItem> tasks, DateOnly today)
    {
        TaskCounts counts = new TaskCounts();
        foreach (TaskItem task in tasks.Where(task => task.Status == TaskStatuses.Open))
        {
            counts.Open++;
            if (task.Urgent) counts.Urgent++;
            if (IsOverdue(task, today)) counts.Overdue++;
        }

        return counts;
    }
}
