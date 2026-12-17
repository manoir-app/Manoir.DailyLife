using MaNoir.DailyLife.Contracts.Models;
using System;

namespace MaNoir.DailyLife.UnitTests;

[TestClass]
public sealed class TodayLogicTests
{
    [TestMethod]
    [DataRow(0, 0, "night")]
    [DataRow(5, 59, "night")]
    [DataRow(6, 0, "morning")]
    [DataRow(11, 59, "morning")]
    [DataRow(12, 0, "afternoon")]
    [DataRow(17, 59, "afternoon")]
    [DataRow(18, 0, "evening")]
    [DataRow(21, 59, "evening")]
    [DataRow(22, 0, "night")]
    public void GetDayPart_ShouldSplitTheDayAtTheExpectedHours(int hours, int minutes, string expectedDayPart)
    {
        Assert.AreEqual(expectedDayPart, TodayLogic.GetDayPart(new TimeSpan(hours, minutes, 0)));
    }

    [TestMethod]
    public void GetSummary_ShouldUseTheLocalTimeOfTheInstallation()
    {
        TimeZoneInfo paris = TimeZoneInfo.CreateCustomTimeZone("Test/Paris", TimeSpan.FromHours(1), "Test/Paris", "Test/Paris");
        // 23:30 UTC on December 5 is 00:30 on December 6 at UTC+1.
        FixedTimeProvider timeProvider = new FixedTimeProvider(new DateTimeOffset(2026, 12, 5, 23, 30, 0, TimeSpan.Zero), paris);

        TodaySummary summary = new TodayLogic(timeProvider).GetSummary();

        Assert.AreEqual("2026-12-06", summary.Date);
        Assert.AreEqual("2026-12-06T00:30:00+01:00", summary.LocalTime);
        Assert.AreEqual(DayParts.Night, summary.DayPart);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow, TimeZoneInfo localTimeZone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        public override TimeZoneInfo LocalTimeZone => localTimeZone;
    }
}
