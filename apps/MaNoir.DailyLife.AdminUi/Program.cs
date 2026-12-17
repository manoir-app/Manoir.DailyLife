using Microsoft.AspNetCore.Builder;
using MaNoir.Core.AdminUi.Hosting;
using MaNoir.DailyLife.Api;

namespace MaNoir.DailyLife.AdminUi;

public static class Program
{
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.AddMaNoirAdminUiHosting();
        builder.AddMaNoirDomainAuthentication();
        DailyLifeApiModule.ConfigureBuilder(builder);

        WebApplication app = builder.Build();
        app.UseMaNoirAdminUiHosting();
        app.UseMaNoirDomainAuthentication();
        DailyLifeApiModule.ConfigureApplication(app);

        app.Run();
    }
}
