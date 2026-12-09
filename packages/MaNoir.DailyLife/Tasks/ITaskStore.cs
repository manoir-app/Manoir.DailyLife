using MaNoir.DailyLife.Contracts.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Tasks;

/// <summary>Where the lists and tasks are kept.</summary>
public interface ITaskStore
{
    Task<List<TaskList>> GetListsAsync(CancellationToken cancellationToken = default);

    Task<TaskList> GetListAsync(string listId, CancellationToken cancellationToken = default);

    Task SaveListAsync(TaskList list, CancellationToken cancellationToken = default);

    /// <summary>Deletes a list and its tasks. Returns false when the list does not exist.</summary>
    Task<bool> DeleteListAsync(string listId, CancellationToken cancellationToken = default);

    /// <summary>Gets the tasks of a list, or of every list when <paramref name="listId"/> is null.</summary>
    Task<List<TaskItem>> GetTasksAsync(string listId = null, CancellationToken cancellationToken = default);

    Task<TaskItem> GetTaskAsync(string taskId, CancellationToken cancellationToken = default);

    Task SaveTaskAsync(TaskItem task, CancellationToken cancellationToken = default);

    Task<bool> DeleteTaskAsync(string taskId, CancellationToken cancellationToken = default);
}
