using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

/// <summary>The REST API of Home Assistant: todo.* entities and todo services.</summary>
public sealed class HomeAssistantClient(HttpClient http) : IHomeAssistantClient
{
    private const string Source = "Home Assistant";

    private async Task<JsonNode> SendAsync(HttpMethod method, string url, string token, string path, JsonNode body, CancellationToken cancellationToken)
    {
        StringContent content = body == null ? null : new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        (int status, string text) = await Http.SendAsync(http, method, Http.Combine(url, path), new AuthenticationHeaderValue("Bearer", token), Source, content, cancellationToken);

        if (status == 401)
            throw new ConnectorException("Home Assistant refused the access token.");
        if (status is < 200 or >= 300)
            throw new ConnectorException($"Home Assistant answered {status}: {Http.Truncate(text)}");

        return Http.TryParse(text);
    }

    public async Task PingAsync(string url, string token, CancellationToken cancellationToken = default)
        => await SendAsync(HttpMethod.Get, url, token, "api/", null, cancellationToken);

    public async Task<List<RemoteList>> ListsAsync(string url, string token, CancellationToken cancellationToken = default)
    {
        JsonArray states = await SendAsync(HttpMethod.Get, url, token, "api/states", null, cancellationToken) as JsonArray ?? [];
        return states
            .Select(state => state?.AsObject())
            .Where(state => state?["entity_id"]?.GetValue<string>().StartsWith("todo.", StringComparison.Ordinal) == true)
            .Select(state =>
            {
                string id = state["entity_id"].GetValue<string>();
                string name = state["attributes"]?["friendly_name"]?.GetValue<string>() ?? id;
                int open = int.TryParse(state["state"]?.GetValue<string>(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) ? count : 0;
                return new RemoteList(id, name, open);
            })
            .OrderBy(list => list.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<List<RemoteTask>> ItemsAsync(string url, string token, string entityId, CancellationToken cancellationToken = default)
    {
        JsonNode response = await SendAsync(HttpMethod.Post, url, token, "api/services/todo/get_items?return_response", new JsonObject { ["entity_id"] = entityId }, cancellationToken);
        JsonArray items = response?["service_response"]?[entityId]?["items"] as JsonArray
            ?? throw new ConnectorException($"Home Assistant gave an unexpected answer for {entityId}.");

        return items.Select(item =>
        {
            JsonObject value = item.AsObject();
            string summary = value["summary"]?.GetValue<string>() ?? "";
            string due = value["due"]?.GetValue<string>();
            return new RemoteTask(
                ExternalId: value["uid"]?.GetValue<string>() ?? summary,
                Title: summary,
                Notes: value["description"]?.GetValue<string>(),
                Completed: value["status"]?.GetValue<string>() == "completed",
                Urgent: false,
                DueDate: due is { Length: >= 10 } && DateOnly.TryParseExact(due[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null,
                ExternalUrl: null,
                Detail: null,
                ExternalType: null);
        }).ToList();
    }

    public async Task AddItemAsync(string url, string token, string entityId, string title, string notes, DateOnly? due, CancellationToken cancellationToken = default)
    {
        JsonObject body = new() { ["entity_id"] = entityId, ["item"] = title };
        if (notes != null) body["description"] = notes;
        if (due.HasValue) body["due_date"] = due.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await SendAsync(HttpMethod.Post, url, token, "api/services/todo/add_item", body, cancellationToken);
    }

    public async Task UpdateItemAsync(string url, string token, string entityId, string uid, bool? completed = null, string rename = null, string notes = null, DateOnly? due = null, CancellationToken cancellationToken = default)
    {
        JsonObject body = new() { ["entity_id"] = entityId, ["item"] = uid };
        if (completed.HasValue) body["status"] = completed.Value ? "completed" : "needs_action";
        if (rename != null) body["rename"] = rename;
        if (notes != null) body["description"] = notes;
        if (due.HasValue) body["due_date"] = due.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await SendAsync(HttpMethod.Post, url, token, "api/services/todo/update_item", body, cancellationToken);
    }

    public async Task RemoveItemAsync(string url, string token, string entityId, string uid, CancellationToken cancellationToken = default)
        => await SendAsync(HttpMethod.Post, url, token, "api/services/todo/remove_item", new JsonObject { ["entity_id"] = entityId, ["item"] = uid }, cancellationToken);
}
