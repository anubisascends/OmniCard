using OmniCard.Collection.Events;
using OmniCard.Shared.Events;

namespace OmniCard.Tests.Web.Events;

/// <summary>Recurring dates, time zones and how long an unpaid seat is kept.</summary>
public class EventScheduleTests
{
    private static readonly TimeZoneInfo Chicago = EventSchedule.Zone("America/Chicago")!;
    private static readonly DateTime Friday = new(2026, 10, 23, 18, 0, 0);

    [Fact]
    public void Weekly_KeepsTheWallTime_WhenTheClocksChange()
    {
        var starts = EventSchedule.Occurrences(Friday, RecurrenceFrequency.Weekly, 3, null);
        Assert.Equal([Friday, Friday.AddDays(7), Friday.AddDays(14)], starts);
        // Daylight saving ends on November 1, 2026: 18:00 is 23:00 UTC before it and 0:00 UTC after it.
        Assert.Equal([23, 23, 0], starts.Select(s => EventSchedule.ToUtc(s, Chicago).Hour));
        Assert.All(starts, s => Assert.Equal(s, EventSchedule.ToLocal(EventSchedule.ToUtc(s, Chicago), Chicago)));
    }

    [Fact]
    public void BiWeekly_RunsUntilTheLastDate_Included()
    {
        Assert.Equal([Friday, Friday.AddDays(14), Friday.AddDays(28)],
            EventSchedule.Occurrences(Friday, RecurrenceFrequency.BiWeekly, null, DateOnly.FromDateTime(Friday).AddDays(28)));
        Assert.Equal(2, EventSchedule.Occurrences(Friday, RecurrenceFrequency.BiWeekly, null, DateOnly.FromDateTime(Friday).AddDays(27)).Count);
    }

    [Fact]
    public void Monthly_KeepsTheDay_OrTheLastDayOfAShorterMonth()
    {
        var starts = EventSchedule.Occurrences(new DateTime(2027, 1, 31, 12, 0, 0), RecurrenceFrequency.Monthly, 4, null);
        Assert.Equal([(1, 31), (2, 28), (3, 31), (4, 30)], starts.Select(s => (s.Month, s.Day)));
    }

    [Fact]
    public void ARepeat_NeedsExactlyOneEnd_AndHasALimit()
    {
        var day = DateOnly.FromDateTime(Friday);
        foreach (var (count, until) in new (int?, DateOnly?)[]
                 { (null, null), (2, day.AddDays(7)), (0, null), (EventSchedule.MaxOccurrences + 1, null), (null, day.AddDays(-1)), (null, day.AddYears(5)) })
            Assert.Throws<ArgumentException>(() => EventSchedule.Occurrences(Friday, RecurrenceFrequency.Weekly, count, until));
    }

    [Fact]
    public void ATimeTheClocksSkip_MovesOnByTheHour() =>
        Assert.Equal(new DateTime(2027, 3, 14, 3, 30, 0), EventSchedule.ToLocal(EventSchedule.ToUtc(new DateTime(2027, 3, 14, 2, 30, 0), Chicago), Chicago));

    [Theory]
    [InlineData(-72, null, -48)] // plenty of time: 24 hours
    [InlineData(-10, null, 0)] // capped at the start
    [InlineData(-10, 30, -0.5)] // capped at the check-in cutoff
    [InlineData(0.5, null, 4)] // signed up at the door: until the end
    public void AnUnpaidSeat_IsKept24Hours_ButNotPastCheckIn(double nowHours, int? cutoff, double expectedHours)
    {
        var start = new DateTime(2026, 6, 10, 18, 0, 0, DateTimeKind.Utc);
        var ev = new StoreEvent { StartsAt = start, EndsAt = start.AddHours(4), CheckInCutoffMinutes = cutoff };
        Assert.Equal(start.AddHours(expectedHours), EventSchedule.HoldUntil(ev, start.AddHours(nowHours)));
    }
}
