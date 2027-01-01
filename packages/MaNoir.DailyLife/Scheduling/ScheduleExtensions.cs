using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace MaNoir.DailyLife.Scheduling;

/// <summary>Reads and writes what DailyLife adds to an action item for recurrence and reminders, under <c>dailylife.*</c> keys.</summary>
public static class ScheduleExtensions
{
    public const string RecurrenceKey = "dailylife.recurrence";
    public const string RemindersKey = "dailylife.reminders";
    public const string RemindersFiredKey = "dailylife.remindersFired";
    public const string RecurrenceSourceKey = "dailylife.recurrenceSource";
    public const string ReminderSourceKey = "dailylife.reminderSource";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static List<RecurrenceRule> GetRecurrence(ActionItem item) => Read<RecurrenceRule>(item, RecurrenceKey);

    public static List<ReminderRule> GetReminders(ActionItem item) => Read<ReminderRule>(item, RemindersKey);

    public static void SetRecurrence(ActionItem item, IEnumerable<RecurrenceRule> rules) => Write(item, RecurrenceKey, rules);

    public static void SetReminders(ActionItem item, IEnumerable<ReminderRule> reminders) => Write(item, RemindersKey, reminders);

    public static bool IsRecurring(ActionItem item) => GetRecurrence(item).Count > 0;

    public static bool HasReminders(ActionItem item) => GetReminders(item).Count > 0;

    /// <summary>The moment a reminder is due, or null when the item has no date or the offset is not a time span.</summary>
    public static DateTimeOffset? ReminderTime(ActionItem item, ReminderRule reminder)
    {
        if (!item.DueDate.HasValue)
            return null;
        if (string.IsNullOrWhiteSpace(reminder.Offset))
            return item.DueDate.Value;

        return TimeSpan.TryParse(reminder.Offset.Trim(), CultureInfo.InvariantCulture, out TimeSpan offset)
            ? item.DueDate.Value + offset
            : null;
    }

    /// <summary>The keys of the reminders already fired for the current date, as <c>dueDate|index</c>.</summary>
    public static HashSet<string> GetFired(ActionItem item) => Read<string>(item, RemindersFiredKey).ToHashSet();

    public static void SetFired(ActionItem item, IEnumerable<string> keys) => Write(item, RemindersFiredKey, keys);

    public static string FiredKey(ActionItem item, int index)
        => item.DueDate.GetValueOrDefault().UtcDateTime.ToString("O", CultureInfo.InvariantCulture) + "|" + index.ToString(CultureInfo.InvariantCulture);

    private static List<T> Read<T>(ActionItem item, string key)
    {
        if (item?.Extensions == null || !item.Extensions.TryGetValue(key, out string json) || string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void Write<T>(ActionItem item, string key, IEnumerable<T> values)
    {
        item.Extensions ??= [];
        List<T> list = values?.ToList() ?? [];
        if (list.Count == 0)
            item.Extensions.Remove(key);
        else
            item.Extensions[key] = JsonSerializer.Serialize(list, JsonOptions);
    }
}
