using Cronos;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MaNoir.DailyLife.Scheduling;

/// <summary>Finds the next date of a recurring task or event.</summary>
public static class RecurrenceCalculator
{
    /// <summary>The first occurrence of the rule strictly after <paramref name="from"/>, or null when the rule gives none.</summary>
    public static DateTimeOffset? Next(RecurrenceRule rule, DateTimeOffset from, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(rule);

        switch (rule.Kind)
        {
            case RecurrenceKinds.Cron:
                return TryParseCron(rule.Expression, out CronExpression cron)
                    ? cron.GetNextOccurrence(from.ToUniversalTime(), timeZone ?? TimeZoneInfo.Utc)
                    : null;
            case RecurrenceKinds.Interval:
                return TryParseInterval(rule.Expression, out TimeSpan interval) ? from + interval : null;
            default:
                return null;
        }
    }

    /// <summary>The nearest occurrence among several rules.</summary>
    public static DateTimeOffset? Next(IEnumerable<RecurrenceRule> rules, DateTimeOffset from, TimeZoneInfo timeZone)
    {
        DateTimeOffset? best = null;
        foreach (RecurrenceRule rule in rules ?? [])
        {
            DateTimeOffset? next = Next(rule, from, timeZone);
            if (next.HasValue && (!best.HasValue || next.Value < best.Value))
                best = next;
        }

        return best;
    }

    /// <summary>Returns an error message when the rule cannot be used, or null.</summary>
    public static string Validate(RecurrenceRule rule)
    {
        if (rule == null || string.IsNullOrWhiteSpace(rule.Kind))
            return "A recurrence rule needs a kind.";

        switch (rule.Kind)
        {
            case RecurrenceKinds.Cron:
                return TryParseCron(rule.Expression, out _) ? null : "A cron expression needs six fields (seconds included).";
            case RecurrenceKinds.Interval:
                return TryParseInterval(rule.Expression, out _) ? null : "An interval must be a positive time span such as 7.00:00:00.";
            default:
                return "Unknown recurrence kind: " + rule.Kind + ".";
        }
    }

    private static bool TryParseCron(string expression, out CronExpression cron)
    {
        cron = null;
        if (string.IsNullOrWhiteSpace(expression))
            return false;

        try
        {
            cron = CronExpression.Parse(expression.Trim(), CronFormat.IncludeSeconds);
            return true;
        }
        catch (CronFormatException)
        {
            return false;
        }
    }

    private static bool TryParseInterval(string expression, out TimeSpan interval)
    {
        interval = default;
        return !string.IsNullOrWhiteSpace(expression)
            && TimeSpan.TryParse(expression.Trim(), CultureInfo.InvariantCulture, out interval)
            && interval > TimeSpan.Zero;
    }
}
