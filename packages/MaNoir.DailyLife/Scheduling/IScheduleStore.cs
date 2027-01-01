using MaNoir.Core.Contracts.Models.ActionItems;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Scheduling;

/// <summary>The action items that come back or remind, as the scheduler needs them. It sees everything: it runs for the house, not for a user.</summary>
public interface IScheduleStore
{
    /// <summary>The todos and events that have recurrence rules or reminders.</summary>
    Task<List<ActionItem>> GetScheduledItemsAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(ActionItem item, CancellationToken cancellationToken = default);
}
