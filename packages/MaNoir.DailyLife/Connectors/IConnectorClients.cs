using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

public interface IHomeAssistantClient
{
    /// <summary>Checks the address and the token.</summary>
    Task PingAsync(string url, string token, CancellationToken cancellationToken = default);

    /// <summary>The todo.* entities (shopping list, local to-do lists...).</summary>
    Task<List<RemoteList>> ListsAsync(string url, string token, CancellationToken cancellationToken = default);

    Task<List<RemoteTask>> ItemsAsync(string url, string token, string entityId, CancellationToken cancellationToken = default);

    Task AddItemAsync(string url, string token, string entityId, string title, string notes, DateOnly? due, CancellationToken cancellationToken = default);

    /// <summary>Updates an item. Only the values that are not null are sent.</summary>
    Task UpdateItemAsync(string url, string token, string entityId, string uid, bool? completed = null, string rename = null, string notes = null, DateOnly? due = null, CancellationToken cancellationToken = default);

    Task RemoveItemAsync(string url, string token, string entityId, string uid, CancellationToken cancellationToken = default);
}

/// <summary>What is asked of Azure DevOps for one followed project.</summary>
public sealed record DevOpsQuery(
    string ProjectId,
    IReadOnlyCollection<string> Levels,
    string Scope,
    string Filter,
    bool UrgentIfPriority1,
    string UrgentTag);

public interface IDevOpsClient
{
    Task<List<DevOpsProject>> ProjectsAsync(string organizationUrl, string pat, CancellationToken cancellationToken = default);

    /// <summary>"Sprint 46 · until 14 November", or null when there is no current iteration.</summary>
    Task<string> CurrentIterationAsync(string organizationUrl, string pat, string projectId, CancellationToken cancellationToken = default);

    /// <summary>The open work items of a project, for the levels, scope and filter chosen.</summary>
    Task<List<RemoteTask>> WorkItemsAsync(string organizationUrl, string pat, DevOpsQuery query, CancellationToken cancellationToken = default);

    /// <summary>Moves a work item to the first "completed" state of its type, or to the first "proposed" one to reopen it.</summary>
    Task SetCompletedAsync(string organizationUrl, string pat, string projectId, string workItemType, string workItemId, bool completed, CancellationToken cancellationToken = default);
}
