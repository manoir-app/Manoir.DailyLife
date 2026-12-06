using Microsoft.AspNetCore.Builder;
using MaNoir.Core.AdminUi.Hosting;
using MaNoir.Core.Contributions;

namespace MaNoir.DailyLife.AdminUi;

public static class Program
{
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.AddMaNoirAdminUiHosting();

        WebApplication app = builder.Build();
        app.UseMaNoirAdminUiHosting();

        string version = null;
        if (typeof(DailyLifePluginDescriptorProvider).Assembly.GetName().Version != null)
            version = typeof(DailyLifePluginDescriptorProvider).Assembly.GetName().Version.ToString(3);

        new PluginRegistrationLogic()
            .PublishPluginDescriptorAsync(DailyLifePluginDescriptorProvider.Create(version))
            .GetAwaiter()
            .GetResult();

        app.Run();
    }
}
