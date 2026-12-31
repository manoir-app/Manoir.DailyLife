using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class CalendarLogicTests
{
    private static CalendarLogic Create(string userId = "michael") => new(new InMemoryCalendarStore(), TestClock.Paris(), new TestUser(userId));

    [TestMethod]
    public async Task CreateEvent_ShouldBelongToTheCallerAndLastOneHourByDefault()
    {
        CalendarLogic logic = Create();

        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest()
        {
            Title = " Dentist ",
            Start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(1))
        });

        Assert.AreEqual("Dentist", created.Title);
        Assert.AreEqual("michael", created.OwnerUserId);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero), created.Start);
        Assert.AreEqual(TimeSpan.FromHours(1), created.End - created.Start);
    }

    [TestMethod]
    public async Task CreateEvent_ShouldRejectBadInput()
    {
        CalendarLogic logic = Create();
        DateTimeOffset start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = " ", Start = start }));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "x", Start = start, End = start.AddHours(-1) }));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "x", Start = start, Household = true, Private = true }));
        await Assert.ThrowsAsync<TaskValidationException>(() => Create(null).CreateEventAsync(new CreateCalendarEventRequest() { Title = "x", Start = start, Private = true }));
    }

    [TestMethod]
    public async Task Agenda_ShouldDefaultToTodayInTheLocalTimeZone()
    {
        CalendarLogic logic = Create();
        // 23:30 UTC on December 6 is December 7 in the test zone.
        await logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "Late", Start = new DateTimeOffset(2026, 12, 6, 22, 30, 0, TimeSpan.Zero) });
        await logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "Yesterday", Start = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero) });
        await logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "Tomorrow", Start = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero) });

        CalendarAgenda agenda = await logic.GetAgendaAsync();

        Assert.AreEqual("2026-12-07", agenda.From);
        CollectionAssert.AreEqual(new[] { "Late" }, agenda.Events.Select(item => item.Title).ToArray());
    }

    [TestMethod]
    public async Task Agenda_ShouldShowAnAllDayEventOnEveryDayItCovers()
    {
        CalendarLogic logic = Create();
        await logic.CreateEventAsync(new CreateCalendarEventRequest()
        {
            Title = "Holidays",
            AllDay = true,
            Start = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.FromHours(1)),
            End = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1))
        });

        Assert.AreEqual(1, (await logic.GetAgendaAsync("2026-12-07", "2026-12-07")).Events.Count);
        Assert.AreEqual(1, (await logic.GetAgendaAsync("2026-12-08", "2026-12-09")).Events.Count);
        Assert.AreEqual(0, (await logic.GetAgendaAsync("2026-12-09", "2026-12-09")).Events.Count);
        Assert.AreEqual(0, (await logic.GetAgendaAsync("2026-12-04", "2026-12-04")).Events.Count);
    }

    [TestMethod]
    public async Task Agenda_ShouldRejectBadPeriods()
    {
        CalendarLogic logic = Create();

        await Assert.ThrowsAsync<TaskValidationException>(() => logic.GetAgendaAsync("12/07/2026"));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.GetAgendaAsync("2026-12-08", "2026-12-07"));
        await Assert.ThrowsAsync<TaskValidationException>(() => logic.GetAgendaAsync("2026-01-01", "2028-01-01"));
    }

    [TestMethod]
    public async Task UpdateEvent_ShouldMoveAnEventKeepingItsLength()
    {
        CalendarLogic logic = Create();
        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest()
        {
            Title = "Meeting",
            Start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero),
            End = new DateTimeOffset(2026, 12, 7, 11, 0, 0, TimeSpan.Zero)
        });

        CalendarEvent moved = await logic.UpdateEventAsync(created.Id, new UpdateCalendarEventRequest() { Start = new DateTimeOffset(2026, 12, 9, 14, 0, 0, TimeSpan.Zero) });

        Assert.AreEqual(TimeSpan.FromHours(2), moved.End - moved.Start);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 9, 16, 0, 0, TimeSpan.Zero), moved.End);
    }

    [TestMethod]
    public async Task UpdateEvent_ShouldTurnAnEventIntoAnAllDayEventAndBack()
    {
        CalendarLogic logic = Create();
        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "Birthday", Start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(1)) });

        CalendarEvent allDay = await logic.UpdateEventAsync(created.Id, new UpdateCalendarEventRequest() { AllDay = true });
        Assert.IsTrue(allDay.AllDay);
        Assert.AreEqual(new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), allDay.Start);
        Assert.AreEqual(TimeSpan.FromDays(1), allDay.End - allDay.Start);

        CalendarEvent timed = await logic.UpdateEventAsync(created.Id, new UpdateCalendarEventRequest() { AllDay = false });
        Assert.IsFalse(timed.AllDay);
        Assert.AreEqual(TimeSpan.FromHours(1), timed.End - timed.Start);
    }

    [TestMethod]
    public async Task UpdateAndDelete_ShouldFailOnAnUnknownEvent()
    {
        CalendarLogic logic = Create();

        await Assert.ThrowsAsync<TaskNotFoundException>(() => logic.UpdateEventAsync("nope", new UpdateCalendarEventRequest()));
        await Assert.ThrowsAsync<TaskNotFoundException>(() => logic.DeleteEventAsync("nope"));
    }

    [TestMethod]
    public async Task UpdateEvent_ShouldNotLeavePrivateEventsWithoutOwner()
    {
        CalendarLogic logic = Create();
        CalendarEvent created = await logic.CreateEventAsync(new CreateCalendarEventRequest() { Title = "Secret", Start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero), Private = true });

        await Assert.ThrowsAsync<TaskValidationException>(() => logic.UpdateEventAsync(created.Id, new UpdateCalendarEventRequest() { ClearOwner = true }));
    }
}
