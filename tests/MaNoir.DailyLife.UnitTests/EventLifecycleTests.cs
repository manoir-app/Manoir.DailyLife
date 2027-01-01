using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class EventLifecycleTests
{
    private sealed class FakeGateway : IAutomationGateway
    {
        public string LocationId { get; set; } = "home";
        public List<string> Scenarios { get; } = [];
        public List<string> Presence { get; } = [];

        public Task ExecuteScenarioAsync(string sceneId, CancellationToken cancellationToken = default)
        {
            Scenarios.Add(sceneId);
            return Task.CompletedTask;
        }

        public Task<string> GetHomeLocationIdAsync(CancellationToken cancellationToken = default) => Task.FromResult(LocationId);

        public Task<string> ResolveGuestAsync(string name, string email, CancellationToken cancellationToken = default)
            => Task.FromResult("guest-" + (name ?? email));

        public Task NotifyPresenceAsync(string userId, string locationId, string status, CancellationToken cancellationToken = default)
        {
            Presence.Add($"{userId}:{locationId}:{status}");
            return Task.CompletedTask;
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 6, 23, 30, 0, TimeSpan.Zero);

    private static EventLifecycleLogic Create(InMemoryScheduleStore store, FakeGateway gateway, string userId = "michael", DateTimeOffset? now = null)
        => new(store, gateway, TestClock.At(now ?? Now), new TestUser(userId));

    private static ActionItem Party(DateTimeOffset start, TimeSpan? duration = null, bool auto = true)
    {
        ActionItem item = new() { Id = "party", Type = ActionItemType.Event, Label = "Party", DueDate = start, Duration = duration };
        EventExtensions.SetAutomation(item, new EventAutomation() { ScenarioOnStart = "party-on", ScenarioOnEnd = "party-off", AutoActivate = auto });
        EventExtensions.SetParticipants(item,
        [
            new EventParticipant() { UserId = "claire", UpdatePresence = true },
            new EventParticipant() { GuestName = "Jean", GuestEmail = "jean@example.test", UpdatePresence = true },
            new EventParticipant() { UserId = "tom", UpdatePresence = false }
        ]);
        return item;
    }

    [TestMethod]
    public async Task Start_ShouldMoveTheEventOnRunTheScenarioAndFollowPresence()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        ActionItem party = Party(Now);
        store.Items.Add(party);

        bool started = await Create(store, gateway).StartAsync("party");

        Assert.IsTrue(started);
        Assert.AreEqual(ActionItemStatus.InProgress, party.Status);
        CollectionAssert.AreEqual(new[] { "party-on" }, gateway.Scenarios);
        CollectionAssert.AreEqual(new[] { "claire:home:start", "guest-Jean:home:start" }, gateway.Presence);
    }

    [TestMethod]
    public async Task Start_ShouldLimitThePresenceToTheUsersAsked()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        store.Items.Add(Party(Now));

        await Create(store, gateway).StartAsync("party", ["JEAN@example.test"]);

        CollectionAssert.AreEqual(new[] { "guest-Jean:home:start" }, gateway.Presence);
    }

    [TestMethod]
    public async Task End_ShouldFinishTheEventOnce()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        ActionItem party = Party(Now);
        store.Items.Add(party);
        EventLifecycleLogic logic = Create(store, gateway);

        Assert.IsTrue(await logic.EndAsync("party"));
        Assert.IsFalse(await logic.EndAsync("party"));
        Assert.IsFalse(await logic.StartAsync("party"));

        Assert.AreEqual(ActionItemStatus.Done, party.Status);
        CollectionAssert.AreEqual(new[] { "party-off" }, gateway.Scenarios);
        CollectionAssert.AreEqual(new[] { "claire:home:end", "guest-Jean:home:end" }, gateway.Presence);
    }

    [TestMethod]
    public async Task Start_ShouldSkipPresenceWhenTheHouseLocationIsUnknown()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new() { LocationId = null };
        store.Items.Add(Party(Now));

        await Create(store, gateway).StartAsync("party");

        Assert.AreEqual(0, gateway.Presence.Count);
        Assert.AreEqual(1, gateway.Scenarios.Count);
    }

    [TestMethod]
    public async Task StartAndEnd_ShouldNotFindUnknownTasksOrSomeoneElsesPrivateEvents()
    {
        InMemoryScheduleStore store = new();
        ActionItem secret = Party(Now);
        secret.Id = "secret";
        secret.OwnerUserId = "claire";
        secret.PrivacyLevel = ActionPrivacyLevel.Private;
        store.Items.Add(secret);
        store.Items.Add(new ActionItem() { Id = "todo", Type = ActionItemType.Todo, Label = "Bins" });
        EventLifecycleLogic logic = Create(store, new FakeGateway());

        await Assert.ThrowsExactlyAsync<TaskNotFoundException>(() => logic.StartAsync("nope"));
        await Assert.ThrowsExactlyAsync<TaskNotFoundException>(() => logic.StartAsync("todo"));
        await Assert.ThrowsExactlyAsync<TaskNotFoundException>(() => logic.EndAsync("secret"));
        Assert.IsTrue(await Create(store, new FakeGateway(), "claire").EndAsync("secret"));
    }

    [TestMethod]
    public async Task Automatic_ShouldStartAnEventAtItsTimeAndEndItAtItsEnd()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        ActionItem party = Party(Now.AddHours(-1), TimeSpan.FromHours(3));
        store.Items.Add(party);

        Assert.AreEqual(1, await Create(store, gateway).RunAutomaticEventsAsync());
        Assert.AreEqual(ActionItemStatus.InProgress, party.Status);
        Assert.AreEqual(0, await Create(store, gateway).RunAutomaticEventsAsync());

        Assert.AreEqual(1, await Create(store, gateway, now: Now.AddHours(3)).RunAutomaticEventsAsync());
        Assert.AreEqual(ActionItemStatus.Done, party.Status);
        CollectionAssert.AreEqual(new[] { "party-on", "party-off" }, gateway.Scenarios);
    }

    [TestMethod]
    public async Task Automatic_ShouldStartThenEndAnEventThatWasMissedAltogether()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        ActionItem party = Party(Now.AddDays(-2), TimeSpan.FromHours(3));
        store.Items.Add(party);

        Assert.AreEqual(2, await Create(store, gateway).RunAutomaticEventsAsync());

        Assert.AreEqual(ActionItemStatus.Done, party.Status);
        CollectionAssert.AreEqual(new[] { "party-on", "party-off" }, gateway.Scenarios);
    }

    [TestMethod]
    public async Task Automatic_ShouldLeaveEventsThatDidNotAskForIt()
    {
        InMemoryScheduleStore store = new();
        FakeGateway gateway = new();
        store.Items.Add(Party(Now.AddHours(-1), TimeSpan.FromHours(3), auto: false));

        Assert.AreEqual(0, await Create(store, gateway).RunAutomaticEventsAsync());
        Assert.AreEqual(0, gateway.Scenarios.Count);
    }

    [TestMethod]
    public void Participants_ShouldKeepPresenceFlagsNextToTheCoreParticipants()
    {
        ActionItem item = new();
        EventExtensions.SetParticipants(item,
        [
            new EventParticipant() { UserId = " claire ", UpdatePresence = true },
            new EventParticipant() { GuestEmail = "Jean@Example.test" }
        ]);

        List<EventParticipant> back = EventExtensions.GetParticipants(item);

        Assert.AreEqual(2, back.Count);
        Assert.AreEqual("claire", back[0].UserId);
        Assert.IsTrue(back[0].UpdatePresence);
        Assert.IsFalse(back[1].UpdatePresence);

        EventExtensions.SetParticipants(item, []);
        Assert.IsFalse(item.Extensions.ContainsKey(EventExtensions.PresenceKey));
    }

    [TestMethod]
    public async Task CalendarLogic_ShouldCleanParticipantsAndAutomation()
    {
        CalendarLogic logic = new(new InMemoryCalendarStore(), TestClock.At(Now), new TestUser("michael"));
        DateTimeOffset start = new(2026, 12, 7, 17, 0, 0, TimeSpan.Zero);

        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest()
        {
            Title = "Party",
            Start = start,
            Participants = [new EventParticipant() { UserId = "claire" }, new EventParticipant() { UserId = " CLAIRE " }, new EventParticipant() { GuestName = "Jean" }],
            Automation = new EventAutomation() { ScenarioOnStart = " on ", AutoActivate = true }
        });

        Assert.AreEqual(2, created.Participants.Count);
        Assert.AreEqual("on", created.Automation.ScenarioOnStart);
        Assert.AreEqual(EventStatuses.Planned, created.Status);
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "x", Start = start, Participants = [new EventParticipant()] }));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "x", Start = start, Participants = [new EventParticipant() { GuestEmail = "nope" }] }));
    }
}
