using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Scheduling;

public sealed class ActionItemScheduleStore : IScheduleStore
{
    private readonly ActionItemLogic _logic;

    public ActionItemScheduleStore()
        : this(new ActionItemLogic(ActionItemLogic.PublishToNats))
    {
    }

    public ActionItemScheduleStore(ActionItemLogic logic)
    {
        _logic = logic ?? throw new ArgumentNullException(nameof(logic));
    }

    public async Task<List<ActionItem>> GetScheduledItemsAsync(CancellationToken cancellationToken = default)
    {
        List<ActionItem> items = await _logic.QueryItemsAsync(new ActionItemQuery(), cancellationToken);
        return items
            .Where(item => item.Extensions != null
                && (item.Extensions.ContainsKey(ScheduleExtensions.RecurrenceKey)
                    || item.Extensions.ContainsKey(ScheduleExtensions.RemindersKey)
                    || item.Extensions.ContainsKey(Calendar.EventExtensions.AutoActivateKey)))
            .ToList();
    }

    public Task<ActionItem> GetItemAsync(string itemId, CancellationToken cancellationToken = default)
        => _logic.GetItemAsync(itemId, cancellationToken);

    public Task SaveAsync(ActionItem item, CancellationToken cancellationToken = default)
        => _logic.UpsertItemAsync(item, cancellationToken);
}
