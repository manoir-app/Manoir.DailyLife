using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>What the start and the end of an event ask of the rest of the house: scenarios and presence. Best effort, never throws for a delivery failure.</summary>
public interface IAutomationGateway
{
    /// <summary>Asks the home automation to run a scenario.</summary>
    Task ExecuteScenarioAsync(string sceneId, CancellationToken cancellationToken = default);

    /// <summary>The location of the house, where the presence of a participant is set, or null when it is not known.</summary>
    Task<string> GetHomeLocationIdAsync(CancellationToken cancellationToken = default);

    /// <summary>The Core user id of a guest, created when needed, or null when it cannot be made.</summary>
    Task<string> ResolveGuestAsync(string name, string email, CancellationToken cancellationToken = default);

    /// <summary>Tells the Core that a user's presence changed because an event started or ended.</summary>
    Task NotifyPresenceAsync(string userId, string locationId, string status, CancellationToken cancellationToken = default);
}
