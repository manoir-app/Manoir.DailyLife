using System;
using System.Collections.Generic;

namespace MaNoir.DailyLife.Contracts.Models;

/// <summary>The external sources DailyLife can import tasks from.</summary>
public static class ConnectorTypes
{
    public const string HomeAssistant = TaskSources.HomeAssistant;
    public const string AzureDevOps = TaskSources.AzureDevOps;

    /// <summary>Listed so that the screens can show them, but not available yet.</summary>
    public const string MicrosoftToDo = "mstodo";
    public const string Planner = "planner";

    public static readonly IReadOnlyList<string> Available = [HomeAssistant, AzureDevOps];
    public static readonly IReadOnlyList<string> Planned = [MicrosoftToDo, Planner];
}

/// <summary>The state of a source for the "Sources" screen.</summary>
public sealed class ConnectionStatus
{
    /// <summary>One of <see cref="ConnectorTypes"/>.</summary>
    public string Type { get; set; }

    public bool Connected { get; set; }

    /// <summary>A readable summary, for example "2 lists synchronised".</summary>
    public string Summary { get; set; }

    /// <summary>The account or address of the source.</summary>
    public string Account { get; set; }

    public DateTimeOffset? LastSync { get; set; }

    /// <summary>The last synchronisation error, null when all is well.</summary>
    public string Error { get; set; }
}

/// <summary>A list of the source and how it is taken into DailyLife.</summary>
public sealed class ConnectorListConfig
{
    public string Id { get; set; }

    public string Name { get; set; }

    public int TaskCount { get; set; }

    public bool Enabled { get; set; }

    /// <summary>One of <see cref="TaskCategories"/>.</summary>
    public string Category { get; set; }
}

public sealed class HomeAssistantConfig
{
    /// <summary>The address of Home Assistant, for example http://homeassistant.local:8123.</summary>
    public string Url { get; set; }

    /// <summary>A long-lived access token. Never returned; null when saving keeps the current one.</summary>
    public string Token { get; set; }

    /// <summary>When true (default) the imported lists are visible to the household, otherwise only to their owner.</summary>
    public bool Shared { get; set; } = true;

    public List<ConnectorListConfig> Lists { get; set; } = [];
}

public static class DevOpsLevels
{
    public const string Epic = "epic";
    public const string Feature = "feature";
    public const string UserStory = "user_story";
    public const string Task = "task";
    public const string Bug = "bug";

    public static readonly IReadOnlyList<string> All = [Epic, Feature, UserStory, Task, Bug];
    public static readonly IReadOnlyList<string> Default = [UserStory, Task, Bug];
}

public static class DevOpsScopes
{
    public const string All = "all";
    public const string CurrentIteration = "current_iteration";
}

public static class DevOpsFilters
{
    public const string AssignedToMeOpen = "assigned_to_me_open";
    public const string AllOpen = "all_open";
}

public sealed class DevOpsProject
{
    public string Id { get; set; }

    public string Name { get; set; }

    /// <summary>The current iteration, for example "Sprint 46 · until 14 November".</summary>
    public string CurrentIteration { get; set; }
}

public sealed class DevOpsProjectConfig
{
    public string ProjectId { get; set; }

    public string ProjectName { get; set; }

    /// <summary>Some of <see cref="DevOpsLevels"/>. Defaults to user stories, tasks and bugs.</summary>
    public List<string> Levels { get; set; } = [];

    /// <summary>One of <see cref="DevOpsScopes"/>.</summary>
    public string Scope { get; set; } = DevOpsScopes.All;
}

public sealed class DevOpsConfig
{
    /// <summary>For example https://dev.azure.com/my-organisation.</summary>
    public string OrganizationUrl { get; set; }

    /// <summary>A personal access token that reads and writes work items. Never returned; null when saving keeps the current one.</summary>
    public string Pat { get; set; }

    public List<DevOpsProjectConfig> Projects { get; set; } = [];

    /// <summary>One of <see cref="DevOpsFilters"/>.</summary>
    public string Filter { get; set; } = DevOpsFilters.AssignedToMeOpen;

    /// <summary>One of <see cref="TaskCategories"/>.</summary>
    public string Category { get; set; } = TaskCategories.Work;

    /// <summary>Priority 1 is urgent.</summary>
    public bool UrgentIfPriority1 { get; set; } = true;

    /// <summary>A work item with this tag is urgent. Null for no tag rule.</summary>
    public string UrgentTag { get; set; } = "urgent";

    /// <summary>When true (default) the imported lists are visible to the household, otherwise only to their owner.</summary>
    public bool Shared { get; set; } = true;
}
