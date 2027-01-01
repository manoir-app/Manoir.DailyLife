using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

internal sealed class InMemoryConnectionStore : IConnectionStore
{
    public Dictionary<string, DailyLifeConnection> Connections { get; } = [];

    public Task<DailyLifeConnection> GetAsync(string userId, string type, CancellationToken cancellationToken = default)
        => Task.FromResult(Connections.GetValueOrDefault(DailyLifeConnection.IdOf(userId, type)));

    public Task<List<DailyLifeConnection>> GetAllAsync(string userId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Connections.Values.Where(connection => userId == null || connection.UserId == userId).ToList());

    public Task SaveAsync(DailyLifeConnection connection, CancellationToken cancellationToken = default)
    {
        Connections[connection.Id] = connection;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string userId, string type, CancellationToken cancellationToken = default)
    {
        Connections.Remove(DailyLifeConnection.IdOf(userId, type));
        return Task.CompletedTask;
    }
}

internal sealed class InMemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Secrets { get; } = [];

    public Task SetAsync(string secretId, string secret, CancellationToken cancellationToken = default)
    {
        Secrets[secretId] = secret;
        return Task.CompletedTask;
    }

    public Task<string> GetAsync(string secretId, CancellationToken cancellationToken = default)
        => Task.FromResult(Secrets.GetValueOrDefault(secretId));

    public Task DeleteAsync(string secretId, CancellationToken cancellationToken = default)
    {
        Secrets.Remove(secretId);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryExternalTaskStore : IExternalTaskStore
{
    public Dictionary<string, ActionList> Lists { get; } = [];
    public Dictionary<string, ActionItem> Items { get; } = [];

    public Task<List<ActionList>> GetLinkedListsAsync(string serviceId, string userId, CancellationToken cancellationToken = default)
        => Task.FromResult(Lists.Values
            .Where(list => list.ExternalRefs.Any(external => external.ServiceId == serviceId && external.ForUserId == userId))
            .ToList());

    public Task<ActionList> GetListAsync(string listId, CancellationToken cancellationToken = default)
        => Task.FromResult(Lists.GetValueOrDefault(listId));

    public Task SaveListAsync(ActionList list, CancellationToken cancellationToken = default)
    {
        Lists[list.Id] = list;
        return Task.CompletedTask;
    }

    public Task DeleteListAsync(string listId, CancellationToken cancellationToken = default)
    {
        Lists.Remove(listId);
        foreach (string id in Items.Values.Where(item => item.ListId == listId).Select(item => item.Id).ToList())
            Items.Remove(id);
        return Task.CompletedTask;
    }

    public Task<List<ActionItem>> GetItemsAsync(string listId, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.Values.Where(item => item.ListId == listId).ToList());

    public Task SaveItemAsync(ActionItem item, CancellationToken cancellationToken = default)
    {
        Items[item.Id] = item;
        return Task.CompletedTask;
    }

    public Task DeleteItemAsync(string itemId, CancellationToken cancellationToken = default)
    {
        Items.Remove(itemId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeHomeAssistant : IHomeAssistantClient
{
    public List<RemoteList> Lists { get; } = [new RemoteList("todo.shopping", "Shopping", 2), new RemoteList("todo.chores", "Chores", 0)];
    public Dictionary<string, List<RemoteTask>> Items { get; } = [];
    public List<string> Calls { get; } = [];
    public string RefusedToken { get; set; }
    public Exception Failure { get; set; }

    private void Check(string token)
    {
        if (Failure != null) throw Failure;
        if (token == RefusedToken) throw new ConnectorException("Home Assistant refused the access token.");
    }

    public Task PingAsync(string url, string token, CancellationToken cancellationToken = default)
    {
        Check(token);
        Calls.Add("ping " + url);
        return Task.CompletedTask;
    }

    public Task<List<RemoteList>> ListsAsync(string url, string token, CancellationToken cancellationToken = default)
    {
        Check(token);
        return Task.FromResult(Lists.ToList());
    }

    public Task<List<RemoteTask>> ItemsAsync(string url, string token, string entityId, CancellationToken cancellationToken = default)
    {
        Check(token);
        return Task.FromResult(Items.GetValueOrDefault(entityId)?.ToList() ?? []);
    }

    public Task AddItemAsync(string url, string token, string entityId, string title, string notes, DateOnly? due, CancellationToken cancellationToken = default)
    {
        Check(token);
        Calls.Add($"add {entityId} {title} {due:yyyy-MM-dd}");
        if (!Items.TryGetValue(entityId, out List<RemoteTask> items))
            Items[entityId] = items = [];
        items.Add(new RemoteTask("uid-" + (items.Count + 1), title, notes, false, false, due, null, null, null));
        return Task.CompletedTask;
    }

    public Task UpdateItemAsync(string url, string token, string entityId, string uid, bool? completed = null, string rename = null, string notes = null, DateOnly? due = null, CancellationToken cancellationToken = default)
    {
        Check(token);
        Calls.Add($"update {entityId} {uid} completed={completed} rename={rename} notes={notes} due={due:yyyy-MM-dd}");
        return Task.CompletedTask;
    }

    public Task RemoveItemAsync(string url, string token, string entityId, string uid, CancellationToken cancellationToken = default)
    {
        Check(token);
        Calls.Add($"remove {entityId} {uid}");
        return Task.CompletedTask;
    }
}

internal sealed class FakeDevOps : IDevOpsClient
{
    public List<DevOpsProject> Projects { get; } = [new DevOpsProject() { Id = "p1", Name = "Manoir" }, new DevOpsProject() { Id = "p2", Name = "Other" }];
    public Dictionary<string, List<RemoteTask>> Items { get; } = [];
    public List<string> Calls { get; } = [];
    public List<DevOpsQuery> Queries { get; } = [];
    public Exception Failure { get; set; }

    public Task<List<DevOpsProject>> ProjectsAsync(string organizationUrl, string pat, CancellationToken cancellationToken = default)
        => Task.FromResult(Projects.Select(project => new DevOpsProject() { Id = project.Id, Name = project.Name }).ToList());

    public Task<string> CurrentIterationAsync(string organizationUrl, string pat, string projectId, CancellationToken cancellationToken = default)
        => Task.FromResult(projectId == "p1" ? "Sprint 46 · until 14 November" : null);

    public Task<List<RemoteTask>> WorkItemsAsync(string organizationUrl, string pat, DevOpsQuery query, CancellationToken cancellationToken = default)
    {
        if (Failure != null) throw Failure;
        Queries.Add(query);
        return Task.FromResult(Items.GetValueOrDefault(query.ProjectId)?.ToList() ?? []);
    }

    public Task SetCompletedAsync(string organizationUrl, string pat, string projectId, string workItemType, string workItemId, bool completed, CancellationToken cancellationToken = default)
    {
        Calls.Add($"completed {projectId} {workItemType} {workItemId} {completed}");
        return Task.CompletedTask;
    }
}
