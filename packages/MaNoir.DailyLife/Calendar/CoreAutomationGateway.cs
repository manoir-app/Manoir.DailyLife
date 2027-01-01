using Home.Common;
using Home.Common.Messages;
using MaNoir.Core.Contracts.Models.Mesh;
using MaNoir.Core.Contracts.Models.Users;
using MaNoir.Core.Mesh;
using MaNoir.Core.Users;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>Talks to the rest of the house as the legacy events did: over NATS for scenarios and presence, through the Core for guests and the house location.</summary>
public sealed class CoreAutomationGateway : IAutomationGateway
{
    public const string ScenarioTopic = "homeautomation.scenario.execute";

    public Task ExecuteScenarioAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        Publish(new ExecuteScenarioMessage() { SceneId = sceneId });
        return Task.CompletedTask;
    }

    public async Task<string> GetHomeLocationIdAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            AutomationMesh mesh = await new AutomationMeshLogic().GetLocalAsync(cancellationToken);
            return mesh?.LocationId;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.Error.WriteLine(exception);
            return null;
        }
    }

    public async Task<string> ResolveGuestAsync(string name, string email, CancellationToken cancellationToken = default)
    {
        try
        {
            User guest = await new UserLogic().UpsertGuestUserAsync(new User() { Name = name, CommonName = name, MainEmail = email }, cancellationToken);
            return guest?.Id;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.Error.WriteLine(exception);
            return null;
        }
    }

    public Task NotifyPresenceAsync(string userId, string locationId, string status, CancellationToken cancellationToken = default)
    {
        Publish(new PresenceNotificationMessage()
        {
            Data = new PresenceNotificationData()
            {
                ActivityKind = "fromevent",
                AssociatedUser = userId,
                Date = DateTimeOffset.Now,
                IsUserInput = true,
                Status = status,
                LocationId = locationId
            }
        });
        return Task.CompletedTask;
    }

    private static void Publish(BaseMessage message)
    {
        try
        {
            NatsInterprocess.Push(message);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
        }
    }

    /// <summary>The message the home automation listens to. Only the scene matters: DailyLife does not depend on that domain.</summary>
    public sealed class ExecuteScenarioMessage : BaseMessage
    {
        public ExecuteScenarioMessage() : base(ScenarioTopic)
        {
        }

        public string SceneId { get; set; }
    }
}
