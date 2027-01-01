using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MaNoir.DailyLife.Calendar;

/// <summary>
/// What an event keeps beyond the Core action item: which participants have their presence follow the event, and the
/// scenarios of the house. The scenarios are written under the <c>homeautomation.</c> prefix, as the Core note says.
/// </summary>
public static class EventExtensions
{
    public const string PresenceKey = "dailylife.presence";
    public const string ScenarioOnStartKey = "homeautomation.scenarioOnStart";
    public const string ScenarioOnEndKey = "homeautomation.scenarioOnEnd";
    public const string AutoActivateKey = "homeautomation.autoActivate";

    /// <summary>The identity of a participant: the user id, else the guest email, else the guest name.</summary>
    public static string KeyOf(string userId, string guestEmail, string guestName)
    {
        string key = !string.IsNullOrWhiteSpace(userId) ? userId : !string.IsNullOrWhiteSpace(guestEmail) ? guestEmail : guestName;
        return key?.Trim().ToLowerInvariant();
    }

    public static string KeyOf(ActionItemParticipant participant) => KeyOf(participant.UserId, participant.GuestEmail, participant.GuestName);

    public static string KeyOf(EventParticipant participant) => KeyOf(participant.UserId, participant.GuestEmail, participant.GuestName);

    public static List<EventParticipant> GetParticipants(ActionItem item)
    {
        HashSet<string> presence = ReadPresence(item);
        return (item.Participants ?? [])
            .Select(participant => new EventParticipant()
            {
                UserId = participant.UserId,
                GuestName = participant.GuestName,
                GuestEmail = participant.GuestEmail,
                UpdatePresence = presence.Contains(KeyOf(participant))
            })
            .ToList();
    }

    public static void SetParticipants(ActionItem item, IEnumerable<EventParticipant> participants)
    {
        List<EventParticipant> list = participants?.ToList() ?? [];
        item.Participants = list
            .Select(participant => new ActionItemParticipant()
            {
                UserId = Clean(participant.UserId),
                GuestName = Clean(participant.GuestName),
                GuestEmail = Clean(participant.GuestEmail)
            })
            .ToList();

        item.Extensions ??= [];
        string[] presence = list.Where(participant => participant.UpdatePresence).Select(KeyOf).Distinct().ToArray();
        if (presence.Length == 0)
            item.Extensions.Remove(PresenceKey);
        else
            item.Extensions[PresenceKey] = JsonSerializer.Serialize(presence);
    }

    public static EventAutomation GetAutomation(ActionItem item) => new()
    {
        ScenarioOnStart = Get(item, ScenarioOnStartKey),
        ScenarioOnEnd = Get(item, ScenarioOnEndKey),
        AutoActivate = Get(item, AutoActivateKey) == "true"
    };

    public static void SetAutomation(ActionItem item, EventAutomation automation)
    {
        Set(item, ScenarioOnStartKey, Clean(automation?.ScenarioOnStart));
        Set(item, ScenarioOnEndKey, Clean(automation?.ScenarioOnEnd));
        Set(item, AutoActivateKey, automation?.AutoActivate == true ? "true" : null);
    }

    public static string StatusOf(ActionItem item) => item.Status switch
    {
        ActionItemStatus.Done => EventStatuses.Done,
        ActionItemStatus.InProgress => EventStatuses.InProgress,
        _ => EventStatuses.Planned
    };

    public static ActionItemStatus ToItemStatus(string status) => status switch
    {
        EventStatuses.Done => ActionItemStatus.Done,
        EventStatuses.InProgress => ActionItemStatus.InProgress,
        _ => ActionItemStatus.Todo
    };

    private static HashSet<string> ReadPresence(ActionItem item)
    {
        if (item?.Extensions == null || !item.Extensions.TryGetValue(PresenceKey, out string json) || string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            return (JsonSerializer.Deserialize<string[]>(json) ?? []).ToHashSet();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Get(ActionItem item, string key)
        => item?.Extensions != null && item.Extensions.TryGetValue(key, out string value) ? value : null;

    private static void Set(ActionItem item, string key, string value)
    {
        item.Extensions ??= [];
        if (string.IsNullOrEmpty(value))
            item.Extensions.Remove(key);
        else
            item.Extensions[key] = value;
    }

    private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
