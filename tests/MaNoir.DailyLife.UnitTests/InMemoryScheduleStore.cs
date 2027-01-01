using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Scheduling;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

internal sealed class InMemoryScheduleStore : IScheduleStore
{
    private int _next;

    public List<ActionItem> Items { get; } = [];

    public Task<List<ActionItem>> GetScheduledItemsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Items
            .Where(item => item.Extensions.ContainsKey(ScheduleExtensions.RecurrenceKey) || item.Extensions.ContainsKey(ScheduleExtensions.RemindersKey)
                || item.Extensions.ContainsKey(MaNoir.DailyLife.Calendar.EventExtensions.AutoActivateKey))
            .ToList());

    public Task<ActionItem> GetItemAsync(string itemId, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.FirstOrDefault(item => item.Id == itemId));

    public Task SaveAsync(ActionItem item, CancellationToken cancellationToken = default)
    {
        item.Id ??= "generated-" + (++_next);
        if (!Items.Contains(item))
            Items.Add(item);
        return Task.CompletedTask;
    }
}
