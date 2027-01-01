using MaNoir.DailyLife.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api;

/// <summary>Makes the recurring tasks and events come back and fires the reminders, at startup and then every few minutes.</summary>
public sealed class ScheduleWorker(IServiceScopeFactory scopes, ILogger<ScheduleWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using IServiceScope scope = scopes.CreateScope();
            ScheduleLogic schedule = scope.ServiceProvider.GetRequiredService<ScheduleLogic>();
            int rolled = await schedule.RollRecurrencesAsync(cancellationToken);
            int created = await schedule.FireRemindersAsync(cancellationToken);
            if (rolled > 0 || created > 0)
                logger.LogInformation("{Rolled} recurring items moved on, {Created} reminder tasks created", rolled, created);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The schedule run failed");
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
