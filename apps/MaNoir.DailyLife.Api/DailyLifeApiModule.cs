using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MaNoir.Core.Contributions;
using MaNoir.DailyLife.Calendar;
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
