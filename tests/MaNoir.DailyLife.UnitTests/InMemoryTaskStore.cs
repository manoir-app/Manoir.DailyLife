using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

internal sealed class InMemoryTaskStore : ITaskStore
{
    private readonly Dictionary<string, TaskList> _lists = [];
    private readonly Dictionary<string, TaskItem> _tasks = [];

    public Task<List<TaskList>> GetListsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(_lists.Values.ToList());

    public Task<TaskList> GetListAsync(string listId, CancellationToken cancellationToken = default)
        => Task.FromResult(_lists.GetValueOrDefault(listId));

    public Task SaveListAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        _lists[list.Id] = list;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteListAsync(string listId, CancellationToken cancellationToken = default)
    {
        foreach (string id in _tasks.Values.Where(task => task.ListId == listId).Select(task => task.Id).ToList())
            _tasks.Remove(id);
        return Task.FromResult(_lists.Remove(listId));
    }

    public Task<List<TaskItem>> GetTasksAsync(string listId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(_tasks.Values.Where(task => listId == null || task.ListId == listId).ToList());

    public Task<TaskItem> GetTaskAsync(string taskId, CancellationToken cancellationToken = default)
        => Task.FromResult(_tasks.GetValueOrDefault(taskId));

    public Task SaveTaskAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        _tasks[task.Id] = task;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteTaskAsync(string taskId, CancellationToken cancellationToken = default)
        => Task.FromResult(_tasks.Remove(taskId));
}
