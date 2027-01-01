using MaNoir.Core.Contracts.Models.ActionItems;
using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class ScheduleTests
{
    // 23:30 UTC on December 6 is 00:30 on December 7 in the test zone (UTC+1).
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test/Paris", TimeSpan.FromHours(1), "Test/Paris", "Test/Paris");

    private static ScheduleLogic Create(InMemoryScheduleStore store, DateTimeOffset? now = null, string userId = "michael")
        => new(store, new TestClock(now ?? new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero), Zone), new TestUser(userId));

    private static RecurrenceRule Weekly() => new() { Kind = RecurrenceKinds.Interval, Expression = "7.00:00:00" };

    private static ActionItem Task(DateTimeOffset due, ActionItemStatus status, params RecurrenceRule[] rules)
    {
        ActionItem item = new() { Id = "chore", Type = ActionItemType.Todo, Label = "Bins", ListId = "household", DueDate = due, Status = status };
        ScheduleExtensions.SetRecurrence(item, rules);
        return item;
    }

    // --- Rules -----------------------------------------------------------------------------

    [TestMethod]
    public void Next_ShouldFollowACronExpressionInTheLocalTimeZone()
    {
        RecurrenceRule rule = new() { Kind = RecurrenceKinds.Cron, Expression = "0 0 8 * * MON" };

        // Monday December 7 at 08:00 local is 07:00 UTC.
        DateTimeOffset? next = RecurrenceCalculator.Next(rule, new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero), Zone);

        Assert.AreEqual(new DateTimeOffset(2026, 12, 7, 7, 0, 0, TimeSpan.Zero), next);
    }

    [TestMethod]
    public void Next_ShouldTakeTheNearestOfSeveralRules()
    {
        DateTimeOffset from = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

        DateTimeOffset? next = RecurrenceCalculator.Next(
            [Weekly(), new RecurrenceRule() { Kind = RecurrenceKinds.Interval, Expression = "2.00:00:00" }], from, Zone);

        Assert.AreEqual(from.AddDays(2), next);
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow("nope", "* * * * * *")]
    [DataRow("cron", "every monday")]
    [DataRow("cron", "0 8 * * *")]
    [DataRow("interval", "soon")]
    [DataRow("interval", "-1.00:00:00")]
    [DataRow("interval", "00:00:00")]
    public void Validate_ShouldRejectRulesThatCannotBeUsed(string kind, string expression)
    {
        Assert.IsNotNull(RecurrenceCalculator.Validate(new RecurrenceRule() { Kind = kind, Expression = expression }));
    }

    [TestMethod]
    public void CleanReminders_ShouldRejectBadReminders()
    {
        Assert.ThrowsExactly<TaskValidationException>(() => ScheduleValidation.CleanReminders([new ReminderRule() { Kind = "sms", Label = "x" }]));
        Assert.ThrowsExactly<TaskValidationException>(() => ScheduleValidation.CleanReminders([new ReminderRule() { Kind = ReminderKinds.Todo, Label = " " }]));
        Assert.ThrowsExactly<TaskValidationException>(() => ScheduleValidation.CleanReminders([new ReminderRule() { Kind = ReminderKinds.Todo, Label = "x", Offset = "soon" }]));
    }

    [TestMethod]
    public void Extensions_ShouldRoundTripAndIgnoreBrokenJson()
    {
        ActionItem item = new();
        ScheduleExtensions.SetRecurrence(item, [Weekly()]);
        ScheduleExtensions.SetReminders(item, [new ReminderRule() { Kind = ReminderKinds.Greeting, Offset = "-1.00:00:00", Label = "Tomorrow" }]);

        Assert.AreEqual("7.00:00:00", ScheduleExtensions.GetRecurrence(item).Single().Expression);
        Assert.AreEqual("Tomorrow", ScheduleExtensions.GetReminders(item).Single().Label);

        item.Extensions[ScheduleExtensions.RecurrenceKey] = "{broken";
        Assert.AreEqual(0, ScheduleExtensions.GetRecurrence(item).Count);

        ScheduleExtensions.SetRecurrence(item, []);
        Assert.IsFalse(item.Extensions.ContainsKey(ScheduleExtensions.RecurrenceKey));
    }

    // --- Recurrence ------------------------------------------------------------------------

    [TestMethod]
    public async Task Roll_ShouldBringACompletedTaskBackAtItsNextDate()
    {
        InMemoryScheduleStore store = new();
        ActionItem chore = Task(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), ActionItemStatus.Done, Weekly());
        chore.Extensions[ActionItemTaskStore.CompletedAtKey] = "2026-12-07T08:00:00+00:00";
        chore.Extensions["dailylife.urgent"] = "true";
        store.Items.Add(chore);

        int rolled = await Create(store).RollRecurrencesAsync();

        Assert.AreEqual(1, rolled);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), chore.DueDate);
        Assert.AreEqual(ActionItemStatus.Todo, chore.Status);
        Assert.IsFalse(chore.Extensions.ContainsKey(ActionItemTaskStore.CompletedAtKey));

        ActionItem done = store.Items.Single(item => item != chore);
        Assert.AreEqual(ActionItemStatus.Done, done.Status);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), done.DueDate);
        Assert.AreEqual("chore", done.Extensions[ScheduleExtensions.RecurrenceSourceKey]);
        Assert.AreEqual("true", done.Extensions["dailylife.urgent"]);
        Assert.IsFalse(ScheduleExtensions.IsRecurring(done));
    }

    [TestMethod]
    public async Task Roll_ShouldLeaveAnOpenTaskAlone()
    {
        InMemoryScheduleStore store = new();
        store.Items.Add(Task(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), ActionItemStatus.Todo, Weekly()));

        Assert.AreEqual(0, await Create(store).RollRecurrencesAsync());
        Assert.AreEqual(1, store.Items.Count);
    }

    [TestMethod]
    public async Task Roll_ShouldNotFloodTheListsAfterALongStop()
    {
        InMemoryScheduleStore store = new();
        ActionItem chore = Task(new DateTimeOffset(2026, 10, 5, 0, 0, 0, TimeSpan.Zero), ActionItemStatus.Done, Weekly());
        store.Items.Add(chore);

        await Create(store).RollRecurrencesAsync();

        // Today is December 7 locally: the next weekly date after it, from October 5, is December 7 itself (too early) then December 14.
        Assert.AreEqual(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), chore.DueDate);
        Assert.AreEqual(2, store.Items.Count);
    }

    [TestMethod]
    public async Task Roll_ShouldMoveAnEventOnlyOnceItHasEnded()
    {
        InMemoryScheduleStore store = new();
        ActionItem meeting = new()
        {
            Id = "meeting", Type = ActionItemType.Event, Label = "Meeting",
            DueDate = new DateTimeOffset(2026, 12, 6, 22, 0, 0, TimeSpan.Zero), Duration = TimeSpan.FromHours(2)
        };
        ScheduleExtensions.SetRecurrence(meeting, [Weekly()]);
        store.Items.Add(meeting);

        // It ends at 00:00 UTC on December 7, after "now" (23:30 UTC on December 6).
        Assert.AreEqual(0, await Create(store).RollRecurrencesAsync());

        Assert.AreEqual(1, await Create(store, new DateTimeOffset(2026, 12, 7, 0, 5, 0, TimeSpan.Zero)).RollRecurrencesAsync());
        Assert.AreEqual(new DateTimeOffset(2026, 12, 13, 22, 0, 0, TimeSpan.Zero), meeting.DueDate);
        Assert.AreEqual(TimeSpan.FromHours(2), meeting.Duration);
    }

    [TestMethod]
    public async Task Roll_ShouldLeaveAnItemWhoseRulesGiveNothing()
    {
        InMemoryScheduleStore store = new();
        ActionItem chore = Task(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), ActionItemStatus.Done);
        chore.Extensions[ScheduleExtensions.RecurrenceKey] = "[{\"kind\":\"interval\",\"expression\":\"nope\"}]";
        store.Items.Add(chore);

        Assert.AreEqual(0, await Create(store).RollRecurrencesAsync());
        Assert.AreEqual(ActionItemStatus.Done, chore.Status);
    }

    // --- Reminders -------------------------------------------------------------------------

    private static ActionItem WithReminder(DateTimeOffset due, ReminderRule reminder)
    {
        ActionItem item = new() { Id = "birthday", Type = ActionItemType.FullDayEvent, Label = "Birthday", DueDate = due };
        ScheduleExtensions.SetReminders(item, [reminder]);
        return item;
    }

    [TestMethod]
    public async Task Fire_ShouldCreateOneTaskPerUserOnlyOnce()
    {
        InMemoryScheduleStore store = new();
        // Due on December 8, the reminder comes a day and two hours before: 22:00 UTC on December 6, already past.
        ActionItem birthday = WithReminder(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), new ReminderRule()
        {
            Kind = ReminderKinds.Todo, Offset = "-1.02:00:00", Label = "Buy a gift", UserIds = ["michael", "claire"], ListId = "gifts"
        });
        store.Items.Add(birthday);
        ScheduleLogic logic = Create(store);

        Assert.AreEqual(2, await logic.FireRemindersAsync());
        Assert.AreEqual(0, await logic.FireRemindersAsync());

        ActionItem[] tasks = store.Items.Where(item => item.Type == ActionItemType.Todo).ToArray();
        CollectionAssert.AreEquivalent(new[] { "michael", "claire" }, tasks.Select(task => task.OwnerUserId).ToArray());
        Assert.IsTrue(tasks.All(task => task.ListId == "gifts" && task.Label == "Buy a gift"));
        Assert.IsTrue(tasks.All(task => task.Extensions[ScheduleExtensions.ReminderSourceKey] == "birthday"));
        Assert.AreEqual(new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero), tasks[0].DueDate);
    }

    [TestMethod]
    public async Task Fire_ShouldWaitForTheReminderTimeAndGiveUpOnOldOnes()
    {
        InMemoryScheduleStore store = new();
        store.Items.Add(WithReminder(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), new ReminderRule() { Kind = ReminderKinds.Todo, Label = "Later" }));
        store.Items.Add(WithReminder(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), new ReminderRule() { Kind = ReminderKinds.Todo, Label = "Too old" }));
        store.Items[1].Id = "old";

        Assert.AreEqual(0, await Create(store).FireRemindersAsync());
    }

    [TestMethod]
    public async Task Fire_ShouldFireAgainAfterTheItemMovedOn()
    {
        InMemoryScheduleStore store = new();
        ActionItem chore = Task(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), ActionItemStatus.Todo, Weekly());
        ScheduleExtensions.SetReminders(chore, [new ReminderRule() { Kind = ReminderKinds.Todo, Label = "Prepare", Offset = "-1.00:00:00" }]);
        store.Items.Add(chore);

        Assert.AreEqual(1, await Create(store).FireRemindersAsync());

        chore.Status = ActionItemStatus.Done;
        await Create(store).RollRecurrencesAsync();
        Assert.AreEqual(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), chore.DueDate);
        Assert.AreEqual(0, ScheduleExtensions.GetFired(chore).Count);

        // A week later the reminder of the next occurrence is due.
        Assert.AreEqual(1, await Create(store, new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero)).FireRemindersAsync());
    }

    [TestMethod]
    public async Task GetReminders_ShouldListTheGreetingsOfADayThatTheCallerMaySee()
    {
        InMemoryScheduleStore store = new();
        store.Items.Add(WithReminder(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), new ReminderRule() { Kind = ReminderKinds.Greeting, Offset = "-1.00:00:00", Label = "Tomorrow is a birthday" }));
        ActionItem secret = WithReminder(new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), new ReminderRule() { Kind = ReminderKinds.Greeting, Offset = "-1.00:00:00", Label = "Secret" });
        secret.Id = "secret";
        secret.OwnerUserId = "claire";
        secret.PrivacyLevel = ActionPrivacyLevel.Private;
        store.Items.Add(secret);

        var today = await Create(store).GetRemindersAsync();
        var none = await Create(store).GetRemindersAsync("2026-12-09");
        var clairesView = await Create(store, userId: "claire").GetRemindersAsync(kind: ReminderKinds.Greeting);

        CollectionAssert.AreEqual(new[] { "Tomorrow is a birthday" }, today.Select(reminder => reminder.Label).ToArray());
        Assert.AreEqual(0, none.Count);
        Assert.AreEqual(2, clairesView.Count);
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => Create(store).GetRemindersAsync("tomorrow"));
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => Create(store).GetRemindersAsync(kind: "sms"));
    }

    // --- Requests --------------------------------------------------------------------------

    [TestMethod]
    public async Task TasksLogic_ShouldRequireADueDateForRecurrenceAndReminders()
    {
        TasksLogic logic = new(new InMemoryTaskStore(), new TestClock(DateTimeOffset.UnixEpoch, Zone), new TestUser("michael"));
        TaskList list = await logic.CreateListAsync(new CreateTaskListRequest() { Name = "Maison" });

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Bins", Recurrence = [Weekly()] }));

        TaskView created = await logic.CreateTaskAsync(list.Id, new CreateTaskRequest() { Title = "Bins", DueDate = "2026-12-07", Recurrence = [Weekly()] });
        Assert.AreEqual(1, created.Task.Recurrence.Count);

        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { ClearDueDate = true }));
        TaskView cleared = await logic.UpdateTaskAsync(created.Task.Id, new UpdateTaskRequest() { Recurrence = [] });
        Assert.AreEqual(0, cleared.Task.Recurrence.Count);
    }

    [TestMethod]
    public async Task CalendarLogic_ShouldKeepRecurrenceAndReminders()
    {
        CalendarLogic logic = new(new InMemoryCalendarStore(), new TestClock(DateTimeOffset.UnixEpoch, Zone), new TestUser("michael"));

        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest()
        {
            Title = "Class",
            Start = new DateTimeOffset(2026, 12, 7, 17, 0, 0, TimeSpan.Zero),
            Recurrence = [Weekly()],
            Reminders = [new ReminderRule() { Kind = ReminderKinds.Greeting, Label = "Class today" }]
        });

        Assert.AreEqual(1, created.Recurrence.Count);
        Assert.AreEqual(1, created.Reminders.Count);
        await Assert.ThrowsExactlyAsync<TaskValidationException>(() => logic.UpdateEventAsync(created.Id, new UpdateCalendarEventRequest() { Recurrence = [new RecurrenceRule() { Kind = "cron", Expression = "x" }] }));
    }
}
