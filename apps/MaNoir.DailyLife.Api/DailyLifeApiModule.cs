using Microsoft.AspNetCore.Builder;
using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MaNoir.Core.Contributions;
using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Changes;
using MaNoir.DailyLife.Scheduling;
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
        builder.Services.AddScoped<ICalendarStore, ActionItemCalendarStore>();
        builder.Services.AddScoped<CalendarLogic>();
        builder.Services.AddSingleton(provider => new ActionItemChangeDispatcher(
            provider.GetServices<IActionItemChangeHandler>(),
            message => provider.GetService<ILoggerFactory>()?.CreateLogger<ActionItemChangeDispatcher>().LogWarning("{Message}", message)));
        builder.Services.AddHostedService<ActionItemChangeSubscriber>();
        builder.Services.AddScoped<IScheduleStore, ActionItemScheduleStore>();
        builder.Services.AddScoped<ScheduleLogic>();
        builder.Services.AddHttpClient<IHomeAssistantClient, HomeAssistantClient>();
        builder.Services.AddHttpClient<IDevOpsClient, AzureDevOpsClient>();
        builder.Services.AddSingleton<IConnectionStore, MongoConnectionStore>();
        builder.Services.AddSingleton<ISecretStore, CoreSecretStore>();
        builder.Services.AddScoped<IExternalTaskStore, ActionItemExternalTaskStore>();
        builder.Services.AddScoped(provider => new ConnectorService(
            provider.GetRequiredService<IConnectionStore>(),
            provider.GetRequiredService<ISecretStore>(),
            provider.GetRequiredService<IExternalTaskStore>(),
            provider.GetRequiredService<IHomeAssistantClient>(),
            provider.GetRequiredService<IDevOpsClient>(),
            provider.GetService<TimeProvider>(),
            message => provider.GetService<ILoggerFactory>()?.CreateLogger<ConnectorService>().LogWarning("{Message}", message)));
        builder.Services.AddScoped<ITaskSourceSync>(provider => provider.GetRequiredService<ConnectorService>());
        builder.Services.AddHostedService<ConnectorSyncWorker>();
        builder.Services.AddSingleton<IAutomationGateway, CoreAutomationGateway>();
        builder.Services.AddScoped<EventLifecycleLogic>();
        builder.Services.AddHostedService<ScheduleWorker>();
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
