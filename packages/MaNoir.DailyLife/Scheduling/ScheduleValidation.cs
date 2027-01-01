using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MaNoir.DailyLife.Scheduling;

/// <summary>Checks and cleans the recurrence rules and the reminders that come from a request.</summary>
public static class ScheduleValidation
{
    public const int MaxRules = 10;

    public static List<RecurrenceRule> CleanRecurrence(IEnumerable<RecurrenceRule> rules)
    {
        List<RecurrenceRule> list = (rules ?? []).ToList();
        if (list.Count > MaxRules)
            throw new TaskValidationException("There are too many recurrence rules.");

        foreach (RecurrenceRule rule in list)
        {
            string error = RecurrenceCalculator.Validate(rule);
            if (error != null)
                throw new TaskValidationException(error);
        }

        return list
            .Select(rule => new RecurrenceRule() { Kind = rule.Kind, Expression = rule.Expression.Trim() })
            .ToList();
    }

    public static List<ReminderRule> CleanReminders(IEnumerable<ReminderRule> reminders)
    {
        List<ReminderRule> list = (reminders ?? []).ToList();
        if (list.Count > MaxRules)
            throw new TaskValidationException("There are too many reminders.");

        List<ReminderRule> cleaned = [];
        foreach (ReminderRule reminder in list)
        {
            if (reminder == null || !ReminderKinds.All.Contains(reminder.Kind))
                throw new TaskValidationException("Unknown reminder kind: " + reminder?.Kind + ".");
            if (!string.IsNullOrWhiteSpace(reminder.Offset) && !TimeSpan.TryParse(reminder.Offset.Trim(), CultureInfo.InvariantCulture, out _))
                throw new TaskValidationException("A reminder offset must be a time span such as -1.00:00:00.");
            if (string.IsNullOrWhiteSpace(reminder.Label))
                throw new TaskValidationException("A reminder needs a label.");

            cleaned.Add(new ReminderRule()
            {
                Kind = reminder.Kind,
                Offset = string.IsNullOrWhiteSpace(reminder.Offset) ? null : reminder.Offset.Trim(),
                UserIds = (reminder.UserIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct().ToList(),
                ListId = string.IsNullOrWhiteSpace(reminder.ListId) ? null : reminder.ListId.Trim(),
                Label = reminder.Label.Trim(),
                Description = string.IsNullOrWhiteSpace(reminder.Description) ? null : reminder.Description.Trim()
            });
        }

        return cleaned;
    }
}
