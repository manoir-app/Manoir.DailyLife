using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.Core.DataAccess;
using MaNoir.Core.Secrets;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

/// <summary>How a user is connected to a source: its settings, where its secret is kept and how the last synchronisation went.</summary>
public sealed class DailyLifeConnection
{
    /// <summary><c>userId|type</c>: a user has one connection of each type.</summary>
    [BsonId]
    public string Id { get; set; }

    public string UserId { get; set; }

    /// <summary>One of the available <c>ConnectorTypes</c>.</summary>
    public string Type { get; set; }

    /// <summary>The settings of the source as JSON, without its secret.</summary>
    public string SettingsJson { get; set; }

    public string SecretId { get; set; }

    /// <summary>The account or the address, for display.</summary>
    public string Account { get; set; }

    public bool Failed { get; set; }

    public string LastError { get; set; }

    public DateTimeOffset? LastSyncAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static string IdOf(string userId, string type) => userId + "|" + type;
}

public interface IConnectionStore
{
    Task<DailyLifeConnection> GetAsync(string userId, string type, CancellationToken cancellationToken = default);

    /// <summary>The connections of a user, or of everyone when <paramref name="userId"/> is null.</summary>
    Task<List<DailyLifeConnection>> GetAllAsync(string userId = null, CancellationToken cancellationToken = default);

    Task SaveAsync(DailyLifeConnection connection, CancellationToken cancellationToken = default);

    Task DeleteAsync(string userId, string type, CancellationToken cancellationToken = default);
}

/// <summary>Keeps the secrets of the sources (tokens), encrypted.</summary>
public interface ISecretStore
{
    Task SetAsync(string secretId, string secret, CancellationToken cancellationToken = default);

    Task<string> GetAsync(string secretId, CancellationToken cancellationToken = default);

    Task DeleteAsync(string secretId, CancellationToken cancellationToken = default);
}

/// <summary>The lists and the tasks of the Core that come from a source, as the synchronisation needs them.</summary>
public interface IExternalTaskStore
{
    /// <summary>The lists linked to a source for a user.</summary>
    Task<List<ActionList>> GetLinkedListsAsync(string serviceId, string userId, CancellationToken cancellationToken = default);

    Task<ActionList> GetListAsync(string listId, CancellationToken cancellationToken = default);

    Task SaveListAsync(ActionList list, CancellationToken cancellationToken = default);

    /// <summary>Deletes a list and its tasks.</summary>
    Task DeleteListAsync(string listId, CancellationToken cancellationToken = default);

    Task<List<ActionItem>> GetItemsAsync(string listId, CancellationToken cancellationToken = default);

    Task SaveItemAsync(ActionItem item, CancellationToken cancellationToken = default);

    Task DeleteItemAsync(string itemId, CancellationToken cancellationToken = default);
}

public sealed class MongoConnectionStore : IConnectionStore
{
    private readonly IMongoCollection<DailyLifeConnection> _connections = new MongoDbHelper().GetCollection<DailyLifeConnection>();

    public async Task<DailyLifeConnection> GetAsync(string userId, string type, CancellationToken cancellationToken = default)
    {
        string id = DailyLifeConnection.IdOf(userId, type);
        return await _connections.Find(connection => connection.Id == id).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<DailyLifeConnection>> GetAllAsync(string userId = null, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(userId)
            ? _connections.Find(FilterDefinition<DailyLifeConnection>.Empty).ToListAsync(cancellationToken)
            : _connections.Find(connection => connection.UserId == userId).ToListAsync(cancellationToken);

    public Task SaveAsync(DailyLifeConnection connection, CancellationToken cancellationToken = default)
        => _connections.ReplaceOneAsync(item => item.Id == connection.Id, connection, new ReplaceOptions() { IsUpsert = true }, cancellationToken);

    public Task DeleteAsync(string userId, string type, CancellationToken cancellationToken = default)
    {
        string id = DailyLifeConnection.IdOf(userId, type);
        return _connections.DeleteOneAsync(connection => connection.Id == id, cancellationToken);
    }
}

/// <summary>Uses the shared secrets of the Core, which need <c>HOMEAUTOMATION_APIKEY</c> and <c>HOMEAUTOMATION_SECRETS_SALT</c>.</summary>
public sealed class CoreSecretStore : ISecretStore
{
    private readonly SharedSecretLogic _secrets = new();

    public Task SetAsync(string secretId, string secret, CancellationToken cancellationToken = default)
        => _secrets.SetSecretAsync(secretId, secret, cancellationToken);

    public Task<string> GetAsync(string secretId, CancellationToken cancellationToken = default)
        => _secrets.GetSecretAsync(secretId, cancellationToken);

    public async Task DeleteAsync(string secretId, CancellationToken cancellationToken = default)
        => await _secrets.DeleteSecretAsync(secretId, cancellationToken);
}

public sealed class ActionItemExternalTaskStore : IExternalTaskStore
{
    private readonly ActionItemLogic _logic;

    public ActionItemExternalTaskStore()
        : this(new ActionItemLogic(ActionItemLogic.PublishToNats))
    {
    }

    public ActionItemExternalTaskStore(ActionItemLogic logic)
    {
        _logic = logic ?? throw new ArgumentNullException(nameof(logic));
    }

    public async Task<List<ActionList>> GetLinkedListsAsync(string serviceId, string userId, CancellationToken cancellationToken = default)
    {
        List<ActionList> lists = await _logic.GetListsAsync(null, cancellationToken);
        return lists
            .Where(list => !list.IsDeleted && (list.ExternalRefs ?? []).Any(external =>
                external.ServiceId == serviceId && string.Equals(external.ForUserId, userId, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public Task<ActionList> GetListAsync(string listId, CancellationToken cancellationToken = default)
        => _logic.GetListAsync(listId, cancellationToken);

    public async Task SaveListAsync(ActionList list, CancellationToken cancellationToken = default)
        => await _logic.UpsertListAsync(list, cancellationToken);

    public async Task DeleteListAsync(string listId, CancellationToken cancellationToken = default)
        => await _logic.DeleteListAsync(listId, cancellationToken);

    public Task<List<ActionItem>> GetItemsAsync(string listId, CancellationToken cancellationToken = default)
        => _logic.QueryItemsAsync(new ActionItemQuery() { ListId = listId }, cancellationToken);

    public async Task SaveItemAsync(ActionItem item, CancellationToken cancellationToken = default)
        => await _logic.UpsertItemAsync(item, cancellationToken);

    public async Task DeleteItemAsync(string itemId, CancellationToken cancellationToken = default)
        => await _logic.DeleteItemAsync(itemId, cancellationToken);
}
