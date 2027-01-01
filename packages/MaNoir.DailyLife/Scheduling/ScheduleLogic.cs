using MaNoir.Core.ActionItems;
using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Scheduling;

/// <summary>
/// Makes tasks and events come back, and turns reminders into messages and tasks.
/// </summary>
/// <remarks>
/// A recurring item stays one item: its due date moves to the next occurrence and the occurrence that is over is kept as a plain
/// copy that points to it. A task moves on when it is completed, an event when it has ended. When several occurrences were missed,
/// only the last one is kept, so that a stopped server does not flood the lists.
/// </remarks>
public sealed class ScheduleLogic
{
    private const int MaxSkippedOccurrences = 1000;

    private readonly IScheduleStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUser _currentUser;

    public ScheduleLogic(IScheduleStore store, ICurrentUser currentUser = null)
        : this(store, TimeProvider.System, currentUser)
    {
    }

    public ScheduleLogic(IScheduleStore store, TimeProvider timeProvider, ICurrentUser currentUser = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _currentUser = currentUser ?? AnonymousUser.Instance;
    }

    private TimeZoneInfo Zone => _timeProvider.LocalTimeZone;

    /// <summary>Moves every recurring item that is over to its next occurrence. Returns how many moved.</summary>
    public async Task<int> RollRecurrencesAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        int rolled = 0;

        foreach (ActionItem item in await _store.GetScheduledItemsAsync(cancellationToken))
        {
            List<RecurrenceRule> rules = ScheduleExtensions.GetRecurrence(item);
            if (rules.Count == 0 || !item.DueDate.HasValue || !IsOver(item, now))
                continue;

            DateTimeOffset? next = NextOccurrence(item, rules, now);
            if (!next.HasValue)
                continue;

            await _store.SaveAsync(CopyOfOccurrence(item), cancellationToken);

            item.DueDate = next;
            item.Status = ActionItemStatus.Todo;
            item.Extensions?.Remove(ActionItemTaskStore.CompletedAtKey);
            ScheduleExtensions.SetFired(item, []);
            await _store.SaveAsync(item, cancellationToken);
            rolled++;
        }

        return rolled;
    }

    /// <summary>Creates the tasks of the todo reminders that are due. Returns how many tasks were created.</summary>
    public async Task<int> FireRemindersAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        int created = 0;

        foreach (ActionItem item in await _store.GetScheduledItemsAsync(cancellationToken))
        {
            List<ReminderRule> reminders = ScheduleExtensions.GetReminders(item);
            if (reminders.Count == 0 || !item.DueDate.HasValue || item.Status == ActionItemStatus.Done)
                continue;

            HashSet<string> fired = ScheduleExtensions.GetFired(item);
            int before = fired.Count;
            string currentDate = ScheduleExtensions.FiredKey(item, 0).Split('|')[0] + "|";
            fired.RemoveWhere(key => !key.StartsWith(currentDate, StringComparison.Ordinal));

            for (int index = 0; index < reminders.Count; index++)
            {
                ReminderRule reminder = reminders[index];
                DateTimeOffset? at = ScheduleExtensions.ReminderTime(item, reminder);
                string key = ScheduleExtensions.FiredKey(item, index);
                if (reminder.Kind != ReminderKinds.Todo || !at.HasValue || fired.Contains(key))
                    continue;

                // A reminder is given up a day after the later of its time and the due date: an old one must not wake up late.
                DateTimeOffset limit = (at.Value > item.DueDate.Value ? at.Value : item.DueDate.Value).AddDays(1);
                if (at.Value > now || now > limit)
                    continue;

                foreach (string owner in reminder.UserIds.Count > 0 ? reminder.UserIds : [item.OwnerUserId])
                {
                    await _store.SaveAsync(ReminderTask(item, reminder, owner, at.Value), cancellationToken);
                    created++;
                }

                fired.Add(key);
            }

            if (fired.Count != before || created > 0)
            {
                ScheduleExtensions.SetFired(item, fired);
                await _store.SaveAsync(item, cancellationToken);
            }
        }

        return created;
    }

    /// <summary>The reminders due on a day (yyyy-MM-dd, default today) that the caller may see, optionally of one kind.</summary>
    public async Task<List<DueReminder>> GetRemindersAsync(string date = null, string kind = null, CancellationToken cancellationToken = default)
    {
        DateOnly day = string.IsNullOrWhiteSpace(date)
            ? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime)
            : DateOnly.TryParseExact(date, TaskOrdering.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed)
                ? parsed
                : throw new TaskValidationException("The date must be yyyy-MM-dd.");
        if (!string.IsNullOrWhiteSpace(kind) && !ReminderKinds.All.Contains(kind))
            throw new TaskValidationException("Unknown reminder kind: " + kind + ".");

        List<DueReminder> due = [];
        foreach (ActionItem item in await _store.GetScheduledItemsAsync(cancellationToken))
        {
            if (item.Status == ActionItemStatus.Done
                || !item.DueDate.HasValue
                || !ActionItemLogic.IsVisibleTo(item.OwnerUserId, item.PrivacyLevel, _currentUser.UserId))
                continue;

            foreach (ReminderRule reminder in ScheduleExtensions.GetReminders(item))
            {
                DateTimeOffset? at = ScheduleExtensions.ReminderTime(item, reminder);
                if (!at.HasValue || LocalDay(at.Value) != day || (!string.IsNullOrWhiteSpace(kind) && reminder.Kind != kind))
                    continue;

                due.Add(new DueReminder()
                {
                    ItemId = item.Id,
                    ItemTitle = item.Label,
                    Kind = reminder.Kind,
                    At = at.Value,
                    Label = reminder.Label,
                    Description = reminder.Description,
                    UserIds = reminder.UserIds
                });
            }
        }

        return due.OrderBy(reminder => reminder.At).ThenBy(reminder => reminder.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // --- Helpers -------------------------------------------------------------------------

    private static bool IsTask(ActionItem item) => item.Type == ActionItemType.Todo;

    /// <summary>A task is over when it is completed, an event when it has ended.</summary>
    private bool IsOver(ActionItem item, DateTimeOffset now)
    {
        if (IsTask(item))
            return item.Status == ActionItemStatus.Done;

        TimeSpan length = item.Duration ?? (item.Type == ActionItemType.FullDayEvent ? TimeSpan.FromDays(1) : TimeSpan.Zero);
        return item.DueDate.Value + length <= now;
    }

    /// <summary>The first occurrence that is still to come. A task is dated to a day, an event to an instant.</summary>
    private DateTimeOffset? NextOccurrence(ActionItem item, List<RecurrenceRule> rules, DateTimeOffset now)
    {
        DateOnly today = LocalDay(now);
        bool task = IsTask(item) || item.Type == ActionItemType.FullDayEvent;
        TimeSpan length = item.Duration ?? TimeSpan.Zero;

        // A task or a full day event is kept at midnight UTC of its day: the search starts at the end of that day, in local time.
        DateTimeOffset from = task
            ? StartOfLocalDay(DateOnly.FromDateTime(item.DueDate.Value.UtcDateTime).AddDays(1)).AddTicks(-1)
            : item.DueDate.Value;

        for (int i = 0; i < MaxSkippedOccurrences; i++)
        {
            DateTimeOffset? next = RecurrenceCalculator.Next(rules, from, Zone);
            if (!next.HasValue)
                return null;

            DateTimeOffset candidate = task ? new DateTimeOffset(LocalDay(next.Value).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : next.Value;
            bool stillToCome = task ? LocalDay(next.Value) > today : candidate + length > now;
            if (stillToCome)
                return candidate;

            from = task ? StartOfLocalDay(LocalDay(next.Value).AddDays(1)).AddTicks(-1) : next.Value;
        }

        return null;
    }

    /// <summary>A plain copy of the occurrence that is over, with nothing that makes it come back or remind.</summary>
    private static ActionItem CopyOfOccurrence(ActionItem item)
    {
        ActionItem copy = new ActionItem()
        {
            Type = item.Type,
            ListId = item.ListId,
            OwnerUserId = item.OwnerUserId,
            Label = item.Label,
            Description = item.Description,
            Status = item.Status,
            PrivacyLevel = item.PrivacyLevel,
            DueDate = item.DueDate,
            Duration = item.Duration,
            ParentId = item.ParentId,
            Categories = [.. item.Categories ?? []],
            Participants = [.. item.Participants ?? []],
            Origin = item.Origin,
            OriginItemData = item.OriginItemData
        };

        foreach (KeyValuePair<string, string> extension in item.Extensions ?? [])
        {
            if (extension.Key is not (ScheduleExtensions.RecurrenceKey or ScheduleExtensions.RemindersKey or ScheduleExtensions.RemindersFiredKey))
                copy.Extensions[extension.Key] = extension.Value;
        }

        copy.Extensions[ScheduleExtensions.RecurrenceSourceKey] = item.Id;
        return copy;
    }

    private ActionItem ReminderTask(ActionItem item, ReminderRule reminder, string ownerUserId, DateTimeOffset at)
    {
        ActionItem task = new ActionItem()
        {
            Type = ActionItemType.Todo,
            ListId = reminder.ListId ?? ActionItemLogic.HouseholdListId,
            OwnerUserId = string.IsNullOrWhiteSpace(ownerUserId) ? null : ownerUserId,
            Label = reminder.Label,
            Description = reminder.Description,
            Status = ActionItemStatus.Todo,
            PrivacyLevel = item.PrivacyLevel == ActionPrivacyLevel.Private ? ActionPrivacyLevel.Private : ActionPrivacyLevel.SharedWithUsers,
            DueDate = new DateTimeOffset(LocalDay(at).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            Origin = "dailylife"
        };

        task.Extensions[ScheduleExtensions.ReminderSourceKey] = item.Id;
        return task;
    }

    private DateOnly LocalDay(DateTimeOffset value) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(value, Zone).DateTime);

    private DateTimeOffset StartOfLocalDay(DateOnly day)
    {
        DateTime local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }
}
