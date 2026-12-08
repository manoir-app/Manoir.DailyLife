using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Tasks;

/// <summary>
/// Keeps the lists and tasks as action items of the platform Core, so that every domain shares the same todos.
/// DailyLife only stores what is its own under keys prefixed by <c>dailylife.</c> in the item extensions.
/// </summary>
/// <remarks>
/// A list category is kept in the list type, and the source of a synchronised list in its first external reference.
/// Only todos are tasks: calendar events are ignored. Private items are never shown, because this API has no user context yet.
/// </remarks>
public sealed class ActionItemTaskStore : ITaskStore
{
    public const string UrgentKey = "dailylife.urgent";
    public const string PositionKey = "dailylife.position";
    public const string CompletedAtKey = "dailylife.completedAt";

    private readonly ActionItemLogic _logic;

    public ActionItemTaskStore()
        : this(new ActionItemLogic(ActionItemLogic.PublishToNats))
    {
    }

    public ActionItemTaskStore(ActionItemLogic logic)
    {
        _logic = logic ?? throw new ArgumentNullException(nameof(logic));
    }

    public async Task<List<TaskList>> GetListsAsync(CancellationToken cancellationToken = default)
    {
        await _logic.EnsureSystemListsAsync(cancellationToken);
        List<ActionList> lists = await _logic.GetListsAsync(null, cancellationToken);
        return lists
            .Where(list => list.PrivacyLevel != ActionPrivacyLevel.Private)
            .Select(ToTaskList)
            .ToList();
    }

    public async Task<TaskList> GetListAsync(string listId, CancellationToken cancellationToken = default)
    {
        ActionList list = await _logic.GetListAsync(listId, cancellationToken);
        if (list == null || list.IsDeleted || list.PrivacyLevel == ActionPrivacyLevel.Private)
            return null;

        return ToTaskList(list);
    }

    public async Task SaveListAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        ActionList actionList = await _logic.GetListAsync(list.Id, cancellationToken) ?? new ActionList()
        {
            Id = list.Id,
            PrivacyLevel = ActionPrivacyLevel.SharedWithUsers
        };

        actionList.Label = list.Name;
        actionList.ListType = list.Category;
        actionList.IsDeleted = false;
        actionList.ExternalRefs = list.Source == TaskSources.Local
            ? []
            : [new ActionExternalRef() { ServiceId = list.Source }];

        await _logic.UpsertListAsync(actionList, cancellationToken);
    }

    public Task<bool> DeleteListAsync(string listId, CancellationToken cancellationToken = default)
    {
        return _logic.DeleteListAsync(listId, cancellationToken);
    }

    public async Task<List<TaskItem>> GetTasksAsync(string listId = null, CancellationToken cancellationToken = default)
    {
        List<ActionItem> items = await _logic.QueryItemsAsync(new ActionItemQuery()
        {
            ListId = listId,
            Type = ActionItemType.Todo
        }, cancellationToken);

        return items
            .Where(item => item.PrivacyLevel != ActionPrivacyLevel.Private)
            .Select(ToTaskItem)
            .ToList();
    }

    public async Task<TaskItem> GetTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        ActionItem item = await _logic.GetItemAsync(taskId, cancellationToken);
        if (item == null || item.Type != ActionItemType.Todo || item.PrivacyLevel == ActionPrivacyLevel.Private)
            return null;

        return ToTaskItem(item);
    }

    public async Task SaveTaskAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        ActionItem item = await _logic.GetItemAsync(task.Id, cancellationToken) ?? new ActionItem()
        {
            Id = task.Id,
            Type = ActionItemType.Todo,
            PrivacyLevel = ActionPrivacyLevel.SharedWithUsers
        };

        item.ListId = task.ListId;
        item.Label = task.Title;
        item.Description = task.Notes;
        item.Status = task.Status == TaskStatuses.Completed ? ActionItemStatus.Done : ActionItemStatus.Todo;
        item.DueDate = ToDueDate(task.DueDate);
        item.Origin = item.Origin ?? "dailylife";

        SetExtension(item, UrgentKey, task.Urgent ? "true" : null);
        SetExtension(item, PositionKey, task.Position.ToString(CultureInfo.InvariantCulture));
        SetExtension(item, CompletedAtKey, task.CompletedAt?.ToString("O", CultureInfo.InvariantCulture));

        item.ExternalRefs.RemoveAll(externalRef => externalRef.ServiceId == TaskSources.AzureDevOps || externalRef.ServiceId == TaskSources.HomeAssistant);
        if (!string.IsNullOrEmpty(task.ExternalId))
        {
            ActionList list = await _logic.GetListAsync(task.ListId, cancellationToken);
            string serviceId = list?.ExternalRefs?.FirstOrDefault()?.ServiceId ?? TaskSources.Local;
            item.ExternalRefs.Add(new ActionExternalRef()
            {
                ServiceId = serviceId,
                ItemId = task.ExternalId,
                Url = task.ExternalUrl
            });
        }

        await _logic.UpsertItemAsync(item, cancellationToken);
    }

    public Task<bool> DeleteTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        return _logic.DeleteItemAsync(taskId, cancellationToken);
    }

    public static TaskList ToTaskList(ActionList list)
    {
        string serviceId = list.ExternalRefs?.FirstOrDefault()?.ServiceId;
        return new TaskList()
        {
            Id = list.Id,
            Name = list.Label,
            Category = TaskCategories.All.Contains(list.ListType) ? list.ListType : TaskCategories.Personal,
            Source = serviceId == TaskSources.AzureDevOps || serviceId == TaskSources.HomeAssistant ? serviceId : TaskSources.Local
        };
    }

    public static TaskItem ToTaskItem(ActionItem item)
    {
        ActionExternalRef externalRef = item.ExternalRefs?.FirstOrDefault();
        return new TaskItem()
        {
            Id = item.Id,
            ListId = item.ListId,
            Title = item.Label,
            Notes = item.Description,
            Status = item.Status == ActionItemStatus.Done ? TaskStatuses.Completed : TaskStatuses.Open,
            Urgent = GetExtension(item, UrgentKey) == "true",
            DueDate = item.DueDate.HasValue
                ? DateOnly.FromDateTime(item.DueDate.Value.UtcDateTime).ToString(TaskOrdering.DateFormat, CultureInfo.InvariantCulture)
                : null,
            Position = int.TryParse(GetExtension(item, PositionKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out int position) ? position : 0,
            ExternalId = externalRef?.ItemId,
            ExternalUrl = externalRef?.Url,
            CompletedAt = DateTimeOffset.TryParse(GetExtension(item, CompletedAtKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset completedAt)
                ? completedAt
                : null,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt
        };
    }

    /// <summary>A due date is a day, kept as midnight UTC so that it reads back as the same day.</summary>
    public static DateTimeOffset? ToDueDate(string dueDate)
    {
        if (!TaskOrdering.TryParseDate(dueDate, out DateOnly date))
            return null;

        return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }

    private static string GetExtension(ActionItem item, string key)
    {
        return item.Extensions != null && item.Extensions.TryGetValue(key, out string value) ? value : null;
    }

    private static void SetExtension(ActionItem item, string key, string value)
    {
        item.Extensions ??= [];
        if (value == null)
            item.Extensions.Remove(key);
        else
            item.Extensions[key] = value;
    }
}
