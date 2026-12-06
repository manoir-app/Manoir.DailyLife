using MaNoir.Core.Contracts.Models.Authorization;
using MaNoir.Core.Contracts.Models.Contributions;
using System.Collections.Generic;

namespace MaNoir.DailyLife;

public static class DailyLifePluginDescriptorProvider
{
    public const string PluginId = "daily-life";
    public const string RepositoryUrl = "https://github.com/manoir-app/Manoir.DailyLife";
    public const string AdminUiAccessZoneId = "daily-life.admin-ui";

    /// <summary>The application domain these pages belong to ("Aujourd'hui").</summary>
    public const string DomainId = "today";

    public static PluginDescriptor Create(string version)
    {
        string resolvedVersion = string.IsNullOrWhiteSpace(version) ? "0.0.0" : version;

        return new PluginDescriptor()
        {
            Id = PluginId,
            Label = "Daily life",
            Version = resolvedVersion,
            Description = "The \"Today\" home of MaNoir: what matters right now.",
            Publisher = "MaNoir",
            RepositoryUrl = RepositoryUrl,
            DependencyRepositoryUrls = [],
            AccessZones =
            [
                new AccessZoneDefinition()
                {
                    Id = AdminUiAccessZoneId,
                    Label = "Daily life",
                    Description = "Access to the \"Today\" pages."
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
                    Description = "The \"Today\" home pages.",
                    CanCreateInstances = false,
                    CanInstallMultipleTimes = false,
                    Tags = ["daily-life"],
                    AdminUi = new AdminUiContributionDefinitionData()
                    {
                        Domains = [DomainId],
                        AccessZoneId = AdminUiAccessZoneId,
                        RequiredAccessLevel = AccessLevel.Read,
                        Pages =
                        [
                            Page("Today", "Home", "/home", "Today", "Aujourd'hui"),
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
