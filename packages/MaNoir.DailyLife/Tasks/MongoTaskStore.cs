using MaNoir.Core.DataAccess;
using MaNoir.DailyLife.Contracts.Models;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Tasks;

/// <summary>Keeps the lists and tasks in the MongoDB of the platform.</summary>
public sealed class MongoTaskStore : ITaskStore
{
    private readonly IMongoCollection<TaskList> _lists;
    private readonly IMongoCollection<TaskItem> _tasks;

    public MongoTaskStore()
    {
        MongoDbHelper mongo = new MongoDbHelper();
        _lists = mongo.Database.GetCollection<TaskList>("DailyLifeTaskLists");
        _tasks = mongo.Database.GetCollection<TaskItem>("DailyLifeTasks");
    }

    public Task<List<TaskList>> GetListsAsync(CancellationToken cancellationToken = default)
    {
        return _lists.Find(list => true).ToListAsync(cancellationToken);
    }

    public Task<TaskList> GetListAsync(string listId, CancellationToken cancellationToken = default)
    {
        return _lists.Find(list => list.Id == listId).FirstOrDefaultAsync(cancellationToken);
    }

    public Task SaveListAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        return _lists.ReplaceOneAsync(existing => existing.Id == list.Id, list, new ReplaceOptions() { IsUpsert = true }, cancellationToken);
    }

    public async Task<bool> DeleteListAsync(string listId, CancellationToken cancellationToken = default)
    {
        DeleteResult result = await _lists.DeleteOneAsync(list => list.Id == listId, cancellationToken);
        if (result.DeletedCount == 0) return false;

        await _tasks.DeleteManyAsync(task => task.ListId == listId, cancellationToken);
        return true;
    }

    public Task<List<TaskItem>> GetTasksAsync(string listId = null, CancellationToken cancellationToken = default)
    {
        return listId == null
            ? _tasks.Find(task => true).ToListAsync(cancellationToken)
            : _tasks.Find(task => task.ListId == listId).ToListAsync(cancellationToken);
    }

    public Task<TaskItem> GetTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        return _tasks.Find(task => task.Id == taskId).FirstOrDefaultAsync(cancellationToken);
    }

    public Task SaveTaskAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        return _tasks.ReplaceOneAsync(existing => existing.Id == task.Id, task, new ReplaceOptions() { IsUpsert = true }, cancellationToken);
    }

    public async Task<bool> DeleteTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        DeleteResult result = await _tasks.DeleteOneAsync(task => task.Id == taskId, cancellationToken);
        return result.DeletedCount > 0;
    }
}
