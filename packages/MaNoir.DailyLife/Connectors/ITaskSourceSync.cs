using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

/// <summary>What the user asked to change on a task of a synchronised list.</summary>
public sealed record TaskChange(bool? Completed, string Title, bool NotesSet, string Notes, bool DueSet, DateOnly? Due);

/// <summary>Carries the changes made in DailyLife back to the source of a synchronised list, before they are saved.</summary>
public interface ITaskSourceSync
{
    /// <summary>Throws <see cref="MaNoir.DailyLife.Tasks.TaskValidationException"/> when the source does not allow the change.</summary>
    Task PushUpdateAsync(TaskList list, TaskItem task, TaskChange change, CancellationToken cancellationToken = default);

    /// <summary>Creates the task in the source, then returns the task as it is now kept in DailyLife.</summary>
    Task<TaskItem> PushCreateAsync(TaskList list, string title, string notes, DateOnly? due, CancellationToken cancellationToken = default);

    Task PushDeleteAsync(TaskList list, TaskItem task, CancellationToken cancellationToken = default);
}
