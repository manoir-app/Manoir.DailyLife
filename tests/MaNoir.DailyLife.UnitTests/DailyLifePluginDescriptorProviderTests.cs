using MaNoir.Core.Contracts.Models.Contributions;
using System.Linq;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class DailyLifePluginDescriptorProviderTests
{
    [TestMethod]
    public void Create_ShouldDeclareTheHomePageInTheTodayDomain()
    {
        PluginDescriptor descriptor = DailyLifePluginDescriptorProvider.Create("1.2.3");

        Assert.AreEqual("daily-life", descriptor.Id);
        Assert.AreEqual("1.2.3", descriptor.Version);
        ContributionDefinition pages = descriptor.Contributions.Single();
        CollectionAssert.AreEqual(new[] { "today" }, pages.AdminUi.Domains.ToArray());
        Assert.AreEqual("/home", pages.AdminUi.Pages.Single().RelativePath);
    }

    [TestMethod]
    public void Create_ShouldFallBackToAZeroVersion()
    {
        Assert.AreEqual("0.0.0", DailyLifePluginDescriptorProvider.Create(null).Version);
    }
}
