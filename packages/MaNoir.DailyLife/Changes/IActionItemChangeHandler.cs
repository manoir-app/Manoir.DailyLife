using Home.Common.Messages;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Changes;

/// <summary>Reacts to an action item changed in the Core, whoever changed it (DailyLife, another domain, an external sync).</summary>
/// <remarks>The future connectors (Microsoft To Do, reminders) plug in here.</remarks>
public interface IActionItemChangeHandler
{
    Task HandleAsync(ActionItemChangedMessage message, CancellationToken cancellationToken = default);
}
