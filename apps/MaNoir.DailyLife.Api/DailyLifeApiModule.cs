using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using MaNoir.Core.Contributions;
using MaNoir.DailyLife.Tasks;

namespace MaNoir.DailyLife.Api;

public static class DailyLifeApiModule
{
    public static void ConfigureBuilder(WebApplicationBuilder builder)
    {
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        builder.Services.AddScoped<ITaskStore, ActionItemTaskStore>();
        builder.Services.AddScoped<TasksLogic>();
        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(DailyLifeApiModule).Assembly);
    }

    public static void ConfigureApplication(WebApplication app)
    {
        string version = null;
        if (typeof(DailyLifeApiModule).Assembly.GetName().Version != null)
            version = typeof(DailyLifeApiModule).Assembly.GetName().Version.ToString(3);

        new PluginRegistrationLogic()
            .PublishPluginDescriptorAsync(DailyLifePluginDescriptorProvider.Create(version))
            .GetAwaiter()
            .GetResult();

        app.MapControllers().RequireAuthorization();
    }
}
