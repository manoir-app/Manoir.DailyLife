using MaNoir.Core.Contracts.Models.Contributions;
using MaNoir.Core.Contracts.Models.Authorization;
using System.Collections.Generic;

namespace MaNoir.DailyLife;

public static class DailyLifePluginDescriptorProvider
{
    public const string PluginId = "daily-life";
    public const string RepositoryUrl = "https://github.com/manoir-app/Manoir.DailyLife";
    public const string AdminUiAccessZoneId = "daily-life.admin-ui";

    /// <summary>The application domain these pages live in ("Aujourd'hui" in the header bar).</summary>
    public const string DomainId = "today";

    public static PluginDescriptor Create(string version)
    {
        string resolvedVersion = string.IsNullOrWhiteSpace(version) ? "0.0.0" : version;

        return new PluginDescriptor()
        {
            Id = PluginId,
            Label = "DailyLife",
            Version = resolvedVersion,
            Description = "The daily life of the household: what matters today, with its tasks.",
            Publisher = "MaNoir",
            RepositoryUrl = RepositoryUrl,
            DependencyRepositoryUrls = [],
            AccessZones =
            [
                new AccessZoneDefinition()
                {
                    Id = AdminUiAccessZoneId,
                    Label = "Today",
                    Description = "Access to the Today pages."
                }
            ],
            // Keep in sync with catalog.contributions in manoir.plugin.yaml.
            Contributions =
            [
                new ContributionDefinition()
                {
                    Id = "daily-life.admin.pages",
                    Kind = ContributionKind.AdminUiPage,
                    Label = "Today",
                    Description = "The Today pages.",
                    CanCreateInstances = false,
                    CanInstallMultipleTimes = false,
                    Tags = ["daily-life", "today"],
                    AdminUi = new AdminUiContributionDefinitionData()
                    {
                        Domains = [DomainId],
                        AccessZoneId = AdminUiAccessZoneId,
                        RequiredAccessLevel = AccessLevel.Read,
                        Pages =
                        [
                            Page("Today", "Home", "/home", "Today", "Aujourd'hui"),
                            Page("Today", "Lists", "/lists", "Lists", "Listes"),
                        ]
                    }
                }
            ],
        };
    }

    private static AdminUiPageDefinition Page(string category, string name, string relativePath, string labelEn, string labelFr)
    {
        return new AdminUiPageDefinition()
        {
            Category = category,
            Name = name,
            RelativePath = relativePath,
            Labels = new Dictionary<string, string>()
            {
                ["en"] = labelEn,
                ["fr-FR"] = labelFr
            }
        };
    }
}
