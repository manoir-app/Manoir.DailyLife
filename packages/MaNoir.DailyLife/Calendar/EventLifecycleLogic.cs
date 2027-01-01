using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Calendar;

/// <summary>
/// The start and the end of an event: its status changes, the scenarios of the house run and the presence of the participants
/// who follow the event is updated. Takes over the <c>events/{id}/start</c> and <c>end</c> of the legacy home graph and the
/// automatic activation of the legacy scheduler.
/// </summary>
public sealed class EventLifecycleLogic
{
    public const string StartStatus = "start";
    public const string EndStatus = "end";

    private readonly IScheduleStore _store;
    private readonly IAutomationGateway _gateway;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUser _currentUser;

    public EventLifecycleLogic(IScheduleStore store, IAutomationGateway gateway, ICurrentUser currentUser = null)
        : this(store, gateway, TimeProvider.System, currentUser)
    {
    }

    public EventLifecycleLogic(IScheduleStore store, IAutomationGateway gateway, TimeProvider timeProvider, ICurrentUser currentUser = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _currentUser = currentUser ?? AnonymousUser.Instance;
    }

    /// <summary>
    /// Starts an event. Returns false when nothing changed because it is already done.
    /// <paramref name="onlyUsers"/> limits the presence update to those users, identified as a participant is (user id, email or name).
    /// </summary>
    public async Task<bool> StartAsync(string eventId, IEnumerable<string> onlyUsers = null, CancellationToken cancellationToken = default)
    {
        ActionItem item = await RequireEventAsync(eventId, cancellationToken);
        if (item.Status == ActionItemStatus.Done)
            return false;

        await StartItemAsync(item, onlyUsers, cancellationToken);
        return true;
    }

    /// <summary>Ends an event. Returns false when nothing changed because it is already done.</summary>
    public async Task<bool> EndAsync(string eventId, CancellationToken cancellationToken = default)
    {
        ActionItem item = await RequireEventAsync(eventId, cancellationToken);
        if (item.Status == ActionItemStatus.Done)
            return false;

        await EndItemAsync(item, cancellationToken);
        return true;
    }

    /// <summary>
    /// Starts the events that asked for it once their time has come, and ends those that are over. An event that was missed
    /// altogether is started then ended, so that its scenarios and presence are not left half done. Returns how many steps ran.
    /// </summary>
    public async Task<int> RunAutomaticEventsAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        int steps = 0;

        foreach (ActionItem item in await _store.GetScheduledItemsAsync(cancellationToken))
        {
            if (!IsEvent(item) || !item.DueDate.HasValue || !EventExtensions.GetAutomation(item).AutoActivate)
                continue;

            if (item.Status == ActionItemStatus.Todo && item.DueDate.Value <= now)
            {
                await StartItemAsync(item, null, cancellationToken);
                steps++;
            }

            if (item.Duration.HasValue
                && item.DueDate.Value + item.Duration.Value <= now
                && item.Status is ActionItemStatus.Todo or ActionItemStatus.InProgress)
            {
                await EndItemAsync(item, cancellationToken);
                steps++;
            }
        }

        return steps;
    }

    // --- Helpers -------------------------------------------------------------------------

    private static bool IsEvent(ActionItem item) => item.Type == ActionItemType.Event || item.Type == ActionItemType.FullDayEvent;

    private async Task<ActionItem> RequireEventAsync(string eventId, CancellationToken cancellationToken)
    {
        ActionItem item = await _store.GetItemAsync(eventId, cancellationToken);
        if (item == null || !IsEvent(item) || !ActionItemLogic.IsVisibleTo(item.OwnerUserId, item.PrivacyLevel, _currentUser.UserId))
            throw new TaskNotFoundException("The event does not exist.");

        return item;
    }

    private async Task StartItemAsync(ActionItem item, IEnumerable<string> onlyUsers, CancellationToken cancellationToken)
    {
        item.Status = ActionItemStatus.InProgress;
        await _store.SaveAsync(item, cancellationToken);

        await RunScenarioAsync(EventExtensions.GetAutomation(item).ScenarioOnStart, cancellationToken);
        await UpdatePresenceAsync(item, StartStatus, onlyUsers, cancellationToken);
    }

    private async Task EndItemAsync(ActionItem item, CancellationToken cancellationToken)
    {
        item.Status = ActionItemStatus.Done;
        await _store.SaveAsync(item, cancellationToken);

        await RunScenarioAsync(EventExtensions.GetAutomation(item).ScenarioOnEnd, cancellationToken);
        await UpdatePresenceAsync(item, EndStatus, null, cancellationToken);
    }

    private async Task RunScenarioAsync(string sceneId, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(sceneId))
            await _gateway.ExecuteScenarioAsync(sceneId, cancellationToken);
    }

    private async Task UpdatePresenceAsync(ActionItem item, string status, IEnumerable<string> onlyUsers, CancellationToken cancellationToken)
    {
        List<EventParticipant> following = EventExtensions.GetParticipants(item).Where(participant => participant.UpdatePresence).ToList();
        if (following.Count == 0)
            return;

        HashSet<string> limit = onlyUsers?
            .Where(user => !string.IsNullOrWhiteSpace(user))
            .Select(user => user.Trim().ToLowerInvariant())
            .ToHashSet();
        if (limit is { Count: 0 })
            limit = null;

        string locationId = await _gateway.GetHomeLocationIdAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(locationId))
            return;

        foreach (EventParticipant participant in following)
        {
            if (limit != null && !limit.Contains(EventExtensions.KeyOf(participant)))
                continue;

            string userId = string.IsNullOrWhiteSpace(participant.UserId)
                ? await _gateway.ResolveGuestAsync(participant.GuestName, participant.GuestEmail, cancellationToken)
                : participant.UserId;

            if (!string.IsNullOrWhiteSpace(userId))
                await _gateway.NotifyPresenceAsync(userId, locationId, status, cancellationToken);
        }
    }
}
