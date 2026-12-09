using System;
using System.IO;
using System.Linq;
using MaNoir.Core.Contracts.Models.Contributions;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class DailyLifePluginDescriptorProviderTests
{
    [TestMethod]
    public void Create_ShouldDeclareTheTodayPagesInTheTodayDomain()
    {
        PluginDescriptor descriptor = DailyLifePluginDescriptorProvider.Create("1.2.3");

        Assert.AreEqual("daily-life", descriptor.Id);
        Assert.AreEqual("1.2.3", descriptor.Version);

        ContributionDefinition contribution = descriptor.Contributions.Single();
        Assert.AreEqual(ContributionKind.AdminUiPage, contribution.Kind);
        CollectionAssert.AreEqual(new[] { "today" }, contribution.AdminUi.Domains.ToArray());
        CollectionAssert.AreEqual(new[] { "/home", "/lists" }, contribution.AdminUi.Pages.Select(page => page.RelativePath).ToArray());
    }

    [TestMethod]
    public void Create_ShouldFallBackToAZeroVersionWhenNoneIsGiven()
    {
        Assert.AreEqual("0.0.0", DailyLifePluginDescriptorProvider.Create(null).Version);
    }

    [TestMethod]
    public void Manifest_ShouldStayInSyncWithTheDescriptor()
    {
        string manifest = File.ReadAllText(FindRepositoryFile("manoir.plugin.yaml"));

        StringAssert.Contains(manifest, "pluginId: " + DailyLifePluginDescriptorProvider.PluginId);
        StringAssert.Contains(manifest, "- " + DailyLifePluginDescriptorProvider.DomainId);
        StringAssert.Contains(manifest, "id: " + DailyLifePluginDescriptorProvider.AdminUiAccessZoneId);
        StringAssert.Contains(manifest, "pathPrefix: /today");
        foreach (string path in DailyLifePluginDescriptorProvider.Create("1.0.0").Contributions.Single().AdminUi.Pages.Select(page => page.RelativePath))
            StringAssert.Contains(manifest, "relativePath: " + path);
    }

    private static string FindRepositoryFile(string fileName)
    {
        DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, fileName);
            if (File.Exists(candidate))
                return candidate;

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Could not find " + fileName + " above " + AppContext.BaseDirectory);
    }
}
