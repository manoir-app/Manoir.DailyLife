using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

/// <summary>
/// Connects DailyLife to Home Assistant and Azure DevOps: keeps the settings, imports the lists and tasks of the source as
/// Core action items, and carries the changes made in DailyLife back to the source.
/// </summary>
/// <remarks>
/// A list and its tasks keep their origin in their first external reference (service, remote identifier, and the user whose
/// connection they come from), which is what <see cref="Tasks.ActionItemTaskStore"/> reads to show their source.
/// </remarks>
public sealed class ConnectorService : ITaskSourceSync
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnectionStore _connections;
    private readonly ISecretStore _secrets;
    private readonly IExternalTaskStore _store;
    private readonly IHomeAssistantClient _homeAssistant;
    private readonly IDevOpsClient _devOps;
    private readonly TimeProvider _timeProvider;
    private readonly Action<string> _log;

    public ConnectorService(
        IConnectionStore connections,
        ISecretStore secrets,
        IExternalTaskStore store,
        IHomeAssistantClient homeAssistant,
        IDevOpsClient devOps,
        TimeProvider timeProvider = null,
        Action<string> log = null)
    {
        _connections = connections ?? throw new ArgumentNullException(nameof(connections));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _homeAssistant = homeAssistant ?? throw new ArgumentNullException(nameof(homeAssistant));
        _devOps = devOps ?? throw new ArgumentNullException(nameof(devOps));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _log = log ?? (_ => { });
    }

    private DateTimeOffset Now => _timeProvider.GetUtcNow();

    private sealed class HomeAssistantSettings
    {
        public string Url { get; set; }
        public bool Shared { get; set; } = true;
    }

    private sealed class DevOpsSettings
    {
        public string OrganizationUrl { get; set; }
        public List<DevOpsProjectConfig> Projects { get; set; } = [];
        public string Filter { get; set; } = DevOpsFilters.AssignedToMeOpen;
        public string Category { get; set; } = TaskCategories.Work;
        public bool UrgentIfPriority1 { get; set; } = true;
        public string UrgentTag { get; set; } = "urgent";
        public bool Shared { get; set; } = true;
    }

    private static T Read<T>(DailyLifeConnection connection) where T : new()
        => string.IsNullOrWhiteSpace(connection?.SettingsJson) ? new T() : JsonSerializer.Deserialize<T>(connection.SettingsJson, JsonOptions) ?? new T();

    private static string SecretIdOf(string userId, string type) => $"dailylife.{type}.{userId}".ToLowerInvariant();

    private static string RequireUser(string userId)
        => string.IsNullOrWhiteSpace(userId) ? throw new TaskValidationException("A signed-in user is required to manage the sources.") : userId;

    private static void RequireAvailable(string type)
    {
        if (!ConnectorTypes.Available.Contains(type))
            throw new TaskNotFoundException(ConnectorTypes.Planned.Contains(type) ? "This source is not available yet." : "Unknown source: " + type + ".");
    }

    // --- State and disconnection ---------------------------------------------------------

    public async Task<List<ConnectionStatus>> GetStatusesAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        List<DailyLifeConnection> connections = await _connections.GetAllAsync(userId, cancellationToken);
        List<ConnectionStatus> statuses = [];

        foreach (string type in ConnectorTypes.Available.Concat(ConnectorTypes.Planned))
        {
            DailyLifeConnection connection = connections.FirstOrDefault(item => item.Type == type);
            if (connection == null)
            {
                statuses.Add(new ConnectionStatus() { Type = type, Connected = false, Summary = ConnectorTypes.Planned.Contains(type) ? "Coming soon" : "Not connected" });
                continue;
            }

            int count = (await _store.GetLinkedListsAsync(type, userId, cancellationToken)).Count;
            string noun = type == ConnectorTypes.AzureDevOps ? "project" : "list";
            statuses.Add(new ConnectionStatus()
            {
                Type = type,
                Connected = true,
                Summary = type == ConnectorTypes.AzureDevOps
                    ? $"{count} {noun}{(count == 1 ? "" : "s")} followed"
                    : $"{count} {noun}{(count == 1 ? "" : "s")} synchronised",
                Account = connection.Account,
                LastSync = connection.LastSyncAt,
                Error = connection.Failed ? connection.LastError : null
            });
        }

        return statuses;
    }

    /// <summary>Forgets the settings and the secret of a source, and removes the lists and tasks imported from it.</summary>
    public async Task DisconnectAsync(string userId, string type, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        RequireAvailable(type);
        DailyLifeConnection connection = await _connections.GetAsync(userId, type, cancellationToken)
            ?? throw new TaskNotFoundException("This source is not connected.");

        foreach (ActionList list in await _store.GetLinkedListsAsync(type, userId, cancellationToken))
            await _store.DeleteListAsync(list.Id, cancellationToken);

        await _secrets.DeleteAsync(connection.SecretId, cancellationToken);
        await _connections.DeleteAsync(userId, type, cancellationToken);
    }

    // --- Home Assistant ------------------------------------------------------------------

    public async Task<HomeAssistantConfig> GetHomeAssistantAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        DailyLifeConnection connection = await _connections.GetAsync(userId, ConnectorTypes.HomeAssistant, cancellationToken);
        if (connection == null)
            return new HomeAssistantConfig();

        HomeAssistantSettings settings = Read<HomeAssistantSettings>(connection);
        string token = await SecretOf(connection, cancellationToken);
        List<ActionList> linked = await _store.GetLinkedListsAsync(ConnectorTypes.HomeAssistant, userId, cancellationToken);

        return new HomeAssistantConfig()
        {
            Url = settings.Url,
            Shared = settings.Shared,
            Lists = (await _homeAssistant.ListsAsync(settings.Url, token, cancellationToken))
                .Select(remote =>
                {
                    ActionList list = linked.FirstOrDefault(item => RemoteIdOf(item) == remote.Id);
                    return new ConnectorListConfig()
                    {
                        Id = remote.Id,
                        Name = remote.Name,
                        TaskCount = remote.OpenCount,
                        Enabled = list != null,
                        Category = CategoryOf(list?.ListType, TaskCategories.Groceries)
                    };
                })
                .ToList()
        };
    }

    public async Task SaveHomeAssistantAsync(string userId, HomeAssistantConfig config, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        ArgumentNullException.ThrowIfNull(config);
        string url = CleanUrl(config.Url, "The address of Home Assistant");
        DailyLifeConnection connection = await _connections.GetAsync(userId, ConnectorTypes.HomeAssistant, cancellationToken);
        string token = !string.IsNullOrWhiteSpace(config.Token) ? config.Token.Trim()
            : connection != null ? await SecretOf(connection, cancellationToken)
            : throw new TaskValidationException("The access token of Home Assistant is required.");

        await _homeAssistant.PingAsync(url, token, cancellationToken);
        Dictionary<string, RemoteList> remote = (await _homeAssistant.ListsAsync(url, token, cancellationToken)).ToDictionary(list => list.Id);

        connection = await SaveConnectionAsync(connection, userId, ConnectorTypes.HomeAssistant,
            JsonSerializer.Serialize(new HomeAssistantSettings() { Url = url, Shared = config.Shared }, JsonOptions),
            token, new Uri(url).Host, cancellationToken);

        List<ActionList> linked = await _store.GetLinkedListsAsync(ConnectorTypes.HomeAssistant, userId, cancellationToken);
        foreach (ConnectorListConfig wanted in config.Lists ?? [])
        {
            ActionList existing = linked.FirstOrDefault(item => RemoteIdOf(item) == wanted.Id);
            if (!wanted.Enabled)
            {
                if (existing != null)
                    await _store.DeleteListAsync(existing.Id, cancellationToken);
                continue;
            }

            if (!remote.TryGetValue(wanted.Id ?? "", out RemoteList source))
                throw new TaskValidationException("Unknown Home Assistant list: " + wanted.Id + ".");

            await SaveLinkedListAsync(existing, ConnectorTypes.HomeAssistant, userId, source.Id, source.Name,
                CleanCategory(wanted.Category, TaskCategories.Groceries), config.Shared, cancellationToken);
        }

        await SyncAsync(connection, cancellationToken);
    }

    // --- Azure DevOps --------------------------------------------------------------------

    public async Task<DevOpsConfig> GetDevOpsAsync(string userId, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        DailyLifeConnection connection = await _connections.GetAsync(userId, ConnectorTypes.AzureDevOps, cancellationToken);
        if (connection == null)
            return new DevOpsConfig();

        DevOpsSettings settings = Read<DevOpsSettings>(connection);
        return new DevOpsConfig()
        {
            OrganizationUrl = settings.OrganizationUrl,
            Projects = settings.Projects,
            Filter = settings.Filter,
            Category = settings.Category,
            UrgentIfPriority1 = settings.UrgentIfPriority1,
            UrgentTag = settings.UrgentTag,
            Shared = settings.Shared
        };
    }

    /// <summary>The projects of the organisation, filtered by name. The current iteration is only looked up for the first results: it costs two calls each.</summary>
    public async Task<List<DevOpsProject>> GetDevOpsProjectsAsync(string userId, string query = null, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        DailyLifeConnection connection = await _connections.GetAsync(userId, ConnectorTypes.AzureDevOps, cancellationToken)
            ?? throw new TaskValidationException("Save the organisation and the PAT of Azure DevOps first.");

        DevOpsSettings settings = Read<DevOpsSettings>(connection);
        string pat = await SecretOf(connection, cancellationToken);
        List<DevOpsProject> all = await _devOps.ProjectsAsync(settings.OrganizationUrl, pat, cancellationToken);
        string text = query?.Trim();
        List<DevOpsProject> found = string.IsNullOrEmpty(text)
            ? all
            : all.Where(project => project.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToList();

        DevOpsProject[] withIteration = await Task.WhenAll(found.Take(15).Select(async project =>
        {
            try
            {
                project.CurrentIteration = await _devOps.CurrentIterationAsync(settings.OrganizationUrl, pat, project.Id, cancellationToken);
            }
            catch (ConnectorException)
            {
            }

            return project;
        }));

        return [.. withIteration, .. found.Skip(15)];
    }

    public async Task SaveDevOpsAsync(string userId, DevOpsConfig config, CancellationToken cancellationToken = default)
    {
        RequireUser(userId);
        ArgumentNullException.ThrowIfNull(config);
        string organization = CleanUrl(config.OrganizationUrl, "The address of the Azure DevOps organisation");
        DailyLifeConnection connection = await _connections.GetAsync(userId, ConnectorTypes.AzureDevOps, cancellationToken);
        string pat = !string.IsNullOrWhiteSpace(config.Pat) ? config.Pat.Trim()
            : connection != null ? await SecretOf(connection, cancellationToken)
            : throw new TaskValidationException("The personal access token (PAT) of Azure DevOps is required.");

        Dictionary<string, DevOpsProject> projects = (await _devOps.ProjectsAsync(organization, pat, cancellationToken)).ToDictionary(project => project.Id);
        string category = CleanCategory(config.Category, TaskCategories.Work);
        if (!string.IsNullOrEmpty(config.Filter) && config.Filter is not (DevOpsFilters.AssignedToMeOpen or DevOpsFilters.AllOpen))
            throw new TaskValidationException("Unknown filter: " + config.Filter + ".");

        List<DevOpsProjectConfig> followed = [];
        foreach (DevOpsProjectConfig project in config.Projects ?? [])
        {
            if (!projects.TryGetValue(project.ProjectId ?? "", out DevOpsProject remote))
                throw new TaskValidationException("Unknown project: " + project.ProjectName + ".");
            if (followed.Any(item => item.ProjectId == project.ProjectId))
                continue;

            string scope = string.IsNullOrEmpty(project.Scope) ? DevOpsScopes.All : project.Scope;
            if (scope is not (DevOpsScopes.All or DevOpsScopes.CurrentIteration))
                throw new TaskValidationException("Unknown scope: " + scope + ".");
            List<string> levels = (project.Levels is { Count: > 0 } ? project.Levels : [.. DevOpsLevels.Default]).Distinct().ToList();
            if (levels.Any(level => !DevOpsLevels.All.Contains(level)))
                throw new TaskValidationException("Unknown level of work item.");

            followed.Add(new DevOpsProjectConfig() { ProjectId = remote.Id, ProjectName = remote.Name, Levels = levels, Scope = scope });
        }

        DevOpsSettings settings = new()
        {
            OrganizationUrl = organization,
            Projects = followed,
            Filter = string.IsNullOrEmpty(config.Filter) ? DevOpsFilters.AssignedToMeOpen : config.Filter,
            Category = category,
            UrgentIfPriority1 = config.UrgentIfPriority1,
            UrgentTag = string.IsNullOrWhiteSpace(config.UrgentTag) ? null : config.UrgentTag.Trim(),
            Shared = config.Shared
        };

        string path = new Uri(organization).AbsolutePath.Trim('/');
        connection = await SaveConnectionAsync(connection, userId, ConnectorTypes.AzureDevOps,
            JsonSerializer.Serialize(settings, JsonOptions), pat, path.Length > 0 ? path : new Uri(organization).Host, cancellationToken);

        List<ActionList> linked = await _store.GetLinkedListsAsync(ConnectorTypes.AzureDevOps, userId, cancellationToken);
        foreach (ActionList list in linked.Where(item => followed.All(project => project.ProjectId != RemoteIdOf(item))))
            await _store.DeleteListAsync(list.Id, cancellationToken);

        foreach (DevOpsProjectConfig project in followed)
        {
            await SaveLinkedListAsync(linked.FirstOrDefault(item => RemoteIdOf(item) == project.ProjectId), ConnectorTypes.AzureDevOps,
                userId, project.ProjectId, project.ProjectName, category, config.Shared, cancellationToken);
        }

        await SyncAsync(connection, cancellationToken);
    }

    // --- Synchronisation -----------------------------------------------------------------

    /// <summary>Synchronises the sources of a user, or of everyone when <paramref name="userId"/> is null.</summary>
    public async Task SyncAllAsync(string userId = null, CancellationToken cancellationToken = default)
    {
        foreach (DailyLifeConnection connection in await _connections.GetAllAsync(userId, cancellationToken))
        {
            if (ConnectorTypes.Available.Contains(connection.Type))
                await SyncAsync(connection, cancellationToken);
        }
    }

    /// <summary>Synchronises one source. A failure is recorded on the connection and not thrown, so that the others still run.</summary>
    public async Task SyncAsync(DailyLifeConnection connection, CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (ActionList list in await _store.GetLinkedListsAsync(connection.Type, connection.UserId, cancellationToken))
                await ApplyAsync(list, await FetchAsync(connection, list, cancellationToken), connection.Type == ConnectorTypes.HomeAssistant, cancellationToken);

            connection.Failed = false;
            connection.LastError = null;
            connection.LastSyncAt = Now;
        }
        catch (ConnectorException exception)
        {
            _log($"Synchronisation of {connection.Type} for {connection.UserId} failed: {exception.Message}");
            connection.Failed = true;
            connection.LastError = exception.Message;
        }

        await _connections.SaveAsync(connection, cancellationToken);
    }

    private async Task<List<RemoteTask>> FetchAsync(DailyLifeConnection connection, ActionList list, CancellationToken cancellationToken)
    {
        string secret = await SecretOf(connection, cancellationToken);
        string remoteId = RemoteIdOf(list);

        if (connection.Type == ConnectorTypes.HomeAssistant)
            return await _homeAssistant.ItemsAsync(Read<HomeAssistantSettings>(connection).Url, secret, remoteId, cancellationToken);

        DevOpsSettings settings = Read<DevOpsSettings>(connection);
        DevOpsProjectConfig project = settings.Projects.FirstOrDefault(item => item.ProjectId == remoteId);
        if (project == null)
            return [];

        return await _devOps.WorkItemsAsync(settings.OrganizationUrl, secret,
            new DevOpsQuery(project.ProjectId, project.Levels is { Count: > 0 } ? project.Levels : DevOpsLevels.Default, project.Scope, settings.Filter, settings.UrgentIfPriority1, settings.UrgentTag),
            cancellationToken);
    }

    /// <summary>Aligns the tasks of a linked list on the source: additions, updates and removals.</summary>
    private async Task ApplyAsync(ActionList list, IReadOnlyList<RemoteTask> remote, bool keepLocalUrgent, CancellationToken cancellationToken)
    {
        string serviceId = ServiceOf(list);
        string userId = list.ExternalRefs.First().ForUserId;
        List<ActionItem> local = await _store.GetItemsAsync(list.Id, cancellationToken);
        Dictionary<string, ActionItem> byExternalId = local
            .Where(item => item.ExternalRefs?.Any(external => external.ServiceId == serviceId) == true)
            .GroupBy(item => item.ExternalRefs.First(external => external.ServiceId == serviceId).ItemId)
            .ToDictionary(group => group.Key, group => group.First());

        int position = 0;
        foreach (RemoteTask task in remote)
        {
            position++;
            bool isNew = !byExternalId.TryGetValue(task.ExternalId, out ActionItem item);
            item ??= new ActionItem()
            {
                Id = Guid.NewGuid().ToString("N"),
                Type = ActionItemType.Todo,
                ListId = list.Id,
                Origin = serviceId,
                ExternalRefs = [new ActionExternalRef() { ServiceId = serviceId, ItemId = task.ExternalId, ForUserId = userId }]
            };

            if (!isNew && !Differs(item, task, position, keepLocalUrgent))
                continue;

            ActionItemStatus status = task.Completed ? ActionItemStatus.Done : ActionItemStatus.Todo;
            if (item.Status != status || isNew)
                Set(item, ActionItemTaskStore.CompletedAtKey, task.Completed ? Now.ToString("O", CultureInfo.InvariantCulture) : null);

            item.Label = task.Title;
            item.Description = task.Notes;
            item.Status = status;
            item.DueDate = task.DueDate.HasValue ? new DateTimeOffset(task.DueDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
            item.OwnerUserId = list.OwnerUserId;
            item.PrivacyLevel = list.PrivacyLevel;
            item.ExternalRefs.First(external => external.ServiceId == serviceId).Url = task.ExternalUrl;
            Set(item, ActionItemTaskStore.PositionKey, position.ToString(CultureInfo.InvariantCulture));
            Set(item, ActionItemTaskStore.DetailKey, task.Detail);
            Set(item, ActionItemTaskStore.ExternalTypeKey, task.ExternalType);
            if (!keepLocalUrgent || isNew)
                Set(item, ActionItemTaskStore.UrgentKey, task.Urgent ? "true" : null);

            await _store.SaveItemAsync(item, cancellationToken);
        }

        HashSet<string> remoteIds = remote.Select(task => task.ExternalId).ToHashSet();
        foreach (ActionItem gone in local.Where(item => !byExternalId.Values.Contains(item) || !remoteIds.Contains(ExternalIdOf(item, serviceId))))
            await _store.DeleteItemAsync(gone.Id, cancellationToken);
    }

    private static bool Differs(ActionItem item, RemoteTask task, int position, bool keepLocalUrgent)
    {
        ActionItemStatus status = task.Completed ? ActionItemStatus.Done : ActionItemStatus.Todo;
        DateTimeOffset? due = task.DueDate.HasValue ? new DateTimeOffset(task.DueDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
        ActionExternalRef external = item.ExternalRefs.First();

        return item.Label != task.Title
            || item.Description != task.Notes
            || item.Status != status
            || item.DueDate != due
            || external.Url != task.ExternalUrl
            || Get(item, ActionItemTaskStore.DetailKey) != task.Detail
            || Get(item, ActionItemTaskStore.ExternalTypeKey) != task.ExternalType
            || Get(item, ActionItemTaskStore.PositionKey) != position.ToString(CultureInfo.InvariantCulture)
            || (!keepLocalUrgent && (Get(item, ActionItemTaskStore.UrgentKey) == "true") != task.Urgent);
    }

    // --- Changes carried back to the source ------------------------------------------------

    public async Task PushUpdateAsync(TaskList list, TaskItem task, TaskChange change, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(task.ExternalId))
            return;

        (DailyLifeConnection connection, string secret, ActionList linked) = await ConnectionOfAsync(list, cancellationToken);

        if (connection.Type == ConnectorTypes.HomeAssistant)
        {
            await _homeAssistant.UpdateItemAsync(Read<HomeAssistantSettings>(connection).Url, secret, RemoteIdOf(linked), task.ExternalId,
                change.Completed, change.Title, change.NotesSet ? change.Notes ?? "" : null, change.DueSet ? change.Due : null, cancellationToken);
            return;
        }

        if (change.Title != null || change.NotesSet || change.DueSet)
            throw new TaskValidationException("Only the state of an Azure DevOps task can be changed here: change the rest in Azure DevOps.");
        if (change.Completed.HasValue)
        {
            await _devOps.SetCompletedAsync(Read<DevOpsSettings>(connection).OrganizationUrl, secret, RemoteIdOf(linked),
                task.ExternalType ?? "Task", task.ExternalId, change.Completed.Value, cancellationToken);
        }
    }

    public async Task<TaskItem> PushCreateAsync(TaskList list, string title, string notes, DateOnly? due, CancellationToken cancellationToken = default)
    {
        (DailyLifeConnection connection, string secret, ActionList linked) = await ConnectionOfAsync(list, cancellationToken);
        if (connection.Type != ConnectorTypes.HomeAssistant)
            throw new TaskValidationException("Tasks of Azure DevOps are created in Azure DevOps, not here.");

        HashSet<string> before = (await _store.GetItemsAsync(list.Id, cancellationToken)).Select(item => item.Id).ToHashSet();
        await _homeAssistant.AddItemAsync(Read<HomeAssistantSettings>(connection).Url, secret, RemoteIdOf(linked), title, notes, due, cancellationToken);
        await ApplyAsync(linked, await FetchAsync(connection, linked, cancellationToken), true, cancellationToken);

        ActionItem created = (await _store.GetItemsAsync(list.Id, cancellationToken))
            .Where(item => !before.Contains(item.Id))
            .OrderByDescending(item => item.Label == title)
            .FirstOrDefault()
            ?? throw new ConnectorException("Home Assistant did not return the item that was added.");

        return ActionItemTaskStore.ToTaskItem(created);
    }

    public async Task PushDeleteAsync(TaskList list, TaskItem task, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(task.ExternalId))
            return;

        (DailyLifeConnection connection, string secret, ActionList linked) = await ConnectionOfAsync(list, cancellationToken);
        if (connection.Type != ConnectorTypes.HomeAssistant)
            throw new TaskValidationException("A task of Azure DevOps is deleted in Azure DevOps.");

        await _homeAssistant.RemoveItemAsync(Read<HomeAssistantSettings>(connection).Url, secret, RemoteIdOf(linked), task.ExternalId, cancellationToken);
    }

    // --- Helpers -------------------------------------------------------------------------

    private async Task<(DailyLifeConnection Connection, string Secret, ActionList List)> ConnectionOfAsync(TaskList list, CancellationToken cancellationToken)
    {
        ActionList linked = await _store.GetListAsync(list.Id, cancellationToken);
        ActionExternalRef external = linked?.ExternalRefs?.FirstOrDefault();
        DailyLifeConnection connection = external == null ? null : await _connections.GetAsync(external.ForUserId, external.ServiceId, cancellationToken);
        if (connection == null)
            throw new TaskValidationException("The source of this list is no longer connected.");

        return (connection, await SecretOf(connection, cancellationToken), linked);
    }

    private async Task<string> SecretOf(DailyLifeConnection connection, CancellationToken cancellationToken)
        => await _secrets.GetAsync(connection.SecretId, cancellationToken) ?? throw new ConnectorException("No token is saved for this source.");

    private async Task<DailyLifeConnection> SaveConnectionAsync(DailyLifeConnection connection, string userId, string type, string settingsJson, string secret, string account, CancellationToken cancellationToken)
    {
        connection ??= new DailyLifeConnection() { Id = DailyLifeConnection.IdOf(userId, type), UserId = userId, Type = type, SecretId = SecretIdOf(userId, type) };
        connection.SettingsJson = settingsJson;
        connection.Account = account;
        connection.UpdatedAt = Now;

        await _secrets.SetAsync(connection.SecretId, secret, cancellationToken);
        await _connections.SaveAsync(connection, cancellationToken);
        return connection;
    }

    private async Task SaveLinkedListAsync(ActionList existing, string serviceId, string userId, string remoteId, string name, string category, bool shared, CancellationToken cancellationToken)
    {
        ActionList list = existing ?? new ActionList()
        {
            Id = Guid.NewGuid().ToString("N"),
            ExternalRefs = [new ActionExternalRef() { ServiceId = serviceId, ItemId = remoteId, ForUserId = userId }]
        };

        list.Label = name;
        list.ListType = category;
        list.OwnerUserId = userId;
        list.PrivacyLevel = shared ? ActionPrivacyLevel.SharedWithUsers : ActionPrivacyLevel.Private;
        await _store.SaveListAsync(list, cancellationToken);

        // The tasks of the list follow its visibility.
        if (existing != null)
        {
            foreach (ActionItem item in await _store.GetItemsAsync(list.Id, cancellationToken))
            {
                if (item.PrivacyLevel == list.PrivacyLevel && item.OwnerUserId == list.OwnerUserId)
                    continue;

                item.PrivacyLevel = list.PrivacyLevel;
                item.OwnerUserId = list.OwnerUserId;
                await _store.SaveItemAsync(item, cancellationToken);
            }
        }
    }

    private static string RemoteIdOf(ActionList list) => list.ExternalRefs?.FirstOrDefault()?.ItemId;

    private static string ServiceOf(ActionList list) => list.ExternalRefs.First().ServiceId;

    private static string ExternalIdOf(ActionItem item, string serviceId)
        => item.ExternalRefs?.FirstOrDefault(external => external.ServiceId == serviceId)?.ItemId;

    private static string CategoryOf(string category, string fallback) => TaskCategories.All.Contains(category) ? category : fallback;

    private static string CleanCategory(string category, string fallback)
    {
        if (string.IsNullOrWhiteSpace(category))
            return fallback;
        if (!TaskCategories.All.Contains(category))
            throw new TaskValidationException("Unknown category: " + category + ".");
        return category;
    }

    private static string CleanUrl(string url, string what)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri uri) || uri.Scheme is not ("http" or "https"))
            throw new TaskValidationException(what + " must be an http or https address.");

        return url.Trim().TrimEnd('/');
    }

    private static string Get(ActionItem item, string key)
        => item.Extensions != null && item.Extensions.TryGetValue(key, out string value) ? value : null;

    private static void Set(ActionItem item, string key, string value)
    {
        item.Extensions ??= [];
        if (value == null)
            item.Extensions.Remove(key);
        else
            item.Extensions[key] = value;
    }
}
