using MaNoir.DailyLife.Contracts.Models;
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

/// <summary>The REST API of Azure DevOps (version 7.1), with a personal access token.</summary>
public sealed class AzureDevOpsClient(HttpClient http) : IDevOpsClient
{
    private const string Source = "Azure DevOps";
    private const string Version = "api-version=7.1";

    /// <summary>The work item types of each level, whatever the process (Agile, Scrum, CMMI, Basic).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> TypesByLevel = new Dictionary<string, string[]>
    {
        [DevOpsLevels.Epic] = ["Epic"],
        [DevOpsLevels.Feature] = ["Feature"],
        [DevOpsLevels.UserStory] = ["User Story", "Product Backlog Item", "Requirement", "Issue"],
        [DevOpsLevels.Task] = ["Task"],
        [DevOpsLevels.Bug] = ["Bug"]
    };

    /// <summary>The states that mean a work item is over, in the standard processes.</summary>
    private static readonly string[] DoneStates = ["Closed", "Done", "Removed", "Resolved", "Completed", "Cut"];

    private async Task<JsonNode> SendAsync(HttpMethod method, string organizationUrl, string pat, string path, JsonNode body, string contentType, CancellationToken cancellationToken)
    {
        StringContent content = body == null ? null : new StringContent(body.ToJsonString(), Encoding.UTF8, contentType);
        AuthenticationHeaderValue authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + pat)));
        (int status, string text) = await Http.SendAsync(http, method, Http.Combine(organizationUrl, path), authorization, Source, content, cancellationToken);

        // A refused token answers 401, or 203 with an HTML sign-in page.
        if (status is 401 or 203)
            throw new ConnectorException("Azure DevOps refused the personal access token (PAT).");

        JsonNode parsed = Http.TryParse(text);
        if (status is < 200 or >= 300)
            throw new ConnectorException($"Azure DevOps answered {status}: {parsed?["message"]?.GetValue<string>() ?? Http.Truncate(text)}");

        return parsed ?? throw new ConnectorException("Azure DevOps gave an unexpected answer.");
    }

    private Task<JsonNode> GetAsync(string organizationUrl, string pat, string path, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Get, organizationUrl, pat, path, null, null, cancellationToken);

    private Task<JsonNode> PostAsync(string organizationUrl, string pat, string path, JsonNode body, CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Post, organizationUrl, pat, path, body, "application/json", cancellationToken);

    public async Task<List<DevOpsProject>> ProjectsAsync(string organizationUrl, string pat, CancellationToken cancellationToken = default)
    {
        JsonNode result = await GetAsync(organizationUrl, pat, $"_apis/projects?$top=1000&{Version}", cancellationToken);
        return (result["value"] as JsonArray ?? [])
            .Select(project => new DevOpsProject() { Id = project["id"].GetValue<string>(), Name = project["name"].GetValue<string>() })
            .OrderBy(project => project.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private async Task<string> DefaultTeamAsync(string organizationUrl, string pat, string projectId, CancellationToken cancellationToken)
    {
        JsonNode project = await GetAsync(organizationUrl, pat, $"_apis/projects/{Uri.EscapeDataString(projectId)}?{Version}", cancellationToken);
        return project["defaultTeam"]?["id"]?.GetValue<string>() ?? throw new ConnectorException("The default team of the project cannot be found.");
    }

    public async Task<string> CurrentIterationAsync(string organizationUrl, string pat, string projectId, CancellationToken cancellationToken = default)
    {
        string team = await DefaultTeamAsync(organizationUrl, pat, projectId, cancellationToken);
        JsonNode result = await GetAsync(organizationUrl, pat, $"{Uri.EscapeDataString(projectId)}/{team}/_apis/work/teamsettings/iterations?$timeframe=current&{Version}", cancellationToken);
        JsonNode iteration = (result["value"] as JsonArray)?.FirstOrDefault();
        if (iteration == null)
            return null;

        string name = iteration["name"]?.GetValue<string>() ?? "";
        string finish = iteration["attributes"]?["finishDate"]?.GetValue<string>();
        return finish != null && DateTime.TryParse(finish, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime date)
            ? $"{name} · until {date.ToString("d MMMM", CultureInfo.InvariantCulture)}"
            : name;
    }

    public static string BuildWiql(DevOpsQuery query)
    {
        static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

        IEnumerable<string> types = query.Levels.Where(TypesByLevel.ContainsKey).SelectMany(level => TypesByLevel[level]).Distinct().Select(Quote);
        StringBuilder wiql = new("SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project");
        wiql.Append($" AND [System.WorkItemType] IN ({string.Join(", ", types)})");
        wiql.Append($" AND [System.State] NOT IN ({string.Join(", ", DoneStates.Select(Quote))})");
        if (query.Filter == DevOpsFilters.AssignedToMeOpen) wiql.Append(" AND [System.AssignedTo] = @Me");
        if (query.Scope == DevOpsScopes.CurrentIteration) wiql.Append(" AND [System.IterationPath] = @CurrentIteration");
        wiql.Append(" ORDER BY [Microsoft.VSTS.Common.Priority] ASC, [System.ChangedDate] DESC");
        return wiql.ToString();
    }

    public async Task<List<RemoteTask>> WorkItemsAsync(string organizationUrl, string pat, DevOpsQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Levels.Count == 0)
            return [];

        string team = await DefaultTeamAsync(organizationUrl, pat, query.ProjectId, cancellationToken);
        JsonNode wiql = await PostAsync(organizationUrl, pat, $"{Uri.EscapeDataString(query.ProjectId)}/{team}/_apis/wit/wiql?$top=500&{Version}", new JsonObject { ["query"] = BuildWiql(query) }, cancellationToken);
        List<int> ids = (wiql["workItems"] as JsonArray ?? []).Select(item => item["id"].GetValue<int>()).ToList();

        string[] fields =
        [
            "System.Id", "System.Title", "System.WorkItemType", "System.State", "System.Tags", "System.TeamProject",
            "Microsoft.VSTS.Common.Priority", "Microsoft.VSTS.Scheduling.DueDate", "Microsoft.VSTS.Scheduling.TargetDate"
        ];

        List<RemoteTask> result = [];
        foreach (int[] chunk in ids.Chunk(200))
        {
            JsonNode batch = await PostAsync(organizationUrl, pat, $"_apis/wit/workitemsbatch?{Version}",
                new JsonObject { ["ids"] = new JsonArray(chunk.Select(id => (JsonNode)id).ToArray()), ["fields"] = new JsonArray(fields.Select(field => (JsonNode)field).ToArray()) }, cancellationToken);
            foreach (JsonNode workItem in batch["value"] as JsonArray ?? [])
                result.Add(ToTask(workItem, organizationUrl, query));
        }

        return result;
    }

    private static RemoteTask ToTask(JsonNode workItem, string organizationUrl, DevOpsQuery query)
    {
        JsonNode fields = workItem["fields"];
        int id = workItem["id"].GetValue<int>();
        string type = fields["System.WorkItemType"]?.GetValue<string>() ?? "";
        int? priority = fields["Microsoft.VSTS.Common.Priority"]?.GetValue<int>();
        string[] tags = (fields["System.Tags"]?.GetValue<string>() ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool urgent = (query.UrgentIfPriority1 && priority == 1)
            || (!string.IsNullOrWhiteSpace(query.UrgentTag) && tags.Contains(query.UrgentTag.Trim(), StringComparer.OrdinalIgnoreCase));

        string dueText = fields["Microsoft.VSTS.Scheduling.DueDate"]?.GetValue<string>() ?? fields["Microsoft.VSTS.Scheduling.TargetDate"]?.GetValue<string>();
        DateOnly? due = dueText != null && DateTime.TryParse(dueText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime date)
            ? DateOnly.FromDateTime(date)
            : null;

        string project = fields["System.TeamProject"]?.GetValue<string>() ?? query.ProjectId;
        string state = fields["System.State"]?.GetValue<string>();
        string detail = priority.HasValue ? $"{type} · Priority {priority} · {state}" : $"{type} · {state}";

        return new RemoteTask(
            ExternalId: id.ToString(CultureInfo.InvariantCulture),
            Title: fields["System.Title"]?.GetValue<string>() ?? $"#{id}",
            Notes: null,
            Completed: false,
            Urgent: urgent,
            DueDate: due,
            ExternalUrl: $"{organizationUrl.TrimEnd('/')}/{Uri.EscapeDataString(project)}/_workitems/edit/{id}",
            Detail: detail,
            ExternalType: type);
    }

    public async Task SetCompletedAsync(string organizationUrl, string pat, string projectId, string workItemType, string workItemId, bool completed, CancellationToken cancellationToken = default)
    {
        JsonNode states = await GetAsync(organizationUrl, pat, $"{Uri.EscapeDataString(projectId)}/_apis/wit/workitemtypes/{Uri.EscapeDataString(workItemType)}/states?{Version}", cancellationToken);
        string wanted = completed ? "Completed" : "Proposed";
        string state = (states["value"] as JsonArray ?? [])
            .FirstOrDefault(item => item["category"]?.GetValue<string>() == wanted)?["name"]?.GetValue<string>()
            ?? throw new ConnectorException($"There is no \"{wanted}\" state for the type {workItemType}.");

        JsonArray patch = new(new JsonObject { ["op"] = "add", ["path"] = "/fields/System.State", ["value"] = state });
        await SendAsync(HttpMethod.Patch, organizationUrl, pat, $"_apis/wit/workitems/{Uri.EscapeDataString(workItemId)}?{Version}", patch, "application/json-patch+json", cancellationToken);
    }
}
