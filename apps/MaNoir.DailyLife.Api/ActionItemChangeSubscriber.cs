using Home.Common;
using Home.Common.Messages;
using MaNoir.DailyLife.Changes;
using Microsoft.Extensions.Hosting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api;

/// <summary>Subscribes to <c>actions.item.changed</c> on NATS for as long as the application runs.</summary>
public sealed class ActionItemChangeSubscriber(ActionItemChangeDispatcher dispatcher) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Task listenerTask = Task.Run(() => NatsInterprocessListener.Run(
            [ActionItemChangedMessage.TopicName],
            (origin, topic, body) => Handle(body, stoppingToken)), CancellationToken.None);

        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            NatsInterprocessListener.Stop();
            await listenerTask;
        }
    }

    private MessageResponse Handle(string body, CancellationToken cancellationToken)
    {
        try
        {
            return dispatcher.DispatchAsync(body, cancellationToken).GetAwaiter().GetResult()
                ? MessageResponse.OK
                : MessageResponse.GenericFail;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return MessageResponse.GenericFail;
        }
    }
}
