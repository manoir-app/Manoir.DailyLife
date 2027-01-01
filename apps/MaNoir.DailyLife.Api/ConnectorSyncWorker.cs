using MaNoir.DailyLife.Connectors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api;

/// <summary>Synchronises every connected source at startup and then every <c>DAILYLIFE_SYNC_INTERVAL_MINUTES</c> (default 10, 0 turns it off).</summary>
public sealed class ConnectorSyncWorker(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<ConnectorSyncWorker> logger) : BackgroundService
{
    public const int DefaultIntervalMinutes = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        int minutes = int.TryParse(configuration["DAILYLIFE_SYNC_INTERVAL_MINUTES"], out int value) ? value : DefaultIntervalMinutes;
        if (minutes <= 0)
            return;

        using PeriodicTimer timer = new(TimeSpan.FromMinutes(minutes));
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
            await scope.ServiceProvider.GetRequiredService<ConnectorService>().SyncAllAsync(null, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The synchronisation of the sources failed");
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
