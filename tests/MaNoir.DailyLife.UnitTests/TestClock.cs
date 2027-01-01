using System;

namespace MaNoir.DailyLife.UnitTests;

internal sealed class TestClock(DateTimeOffset utcNow, TimeZoneInfo localTimeZone) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;

    public override TimeZoneInfo LocalTimeZone => localTimeZone;

    public static TestClock At(DateTimeOffset utcNow) => new(utcNow, Paris().LocalTimeZone);

    /// <summary>23:30 UTC on December 6, 2026, which is already December 7 in the test zone (UTC+1).</summary>
    public static TestClock Paris() => new(
        new DateTimeOffset(2026, 12, 6, 23, 30, 0, TimeSpan.Zero),
        TimeZoneInfo.CreateCustomTimeZone("Test/Paris", TimeSpan.FromHours(1), "Test/Paris", "Test/Paris"));
}

internal sealed class TestUser(string userId) : MaNoir.DailyLife.Tasks.ICurrentUser
{
    public string UserId => userId;
}
