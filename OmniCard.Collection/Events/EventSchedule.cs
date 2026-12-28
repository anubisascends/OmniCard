using OmniCard.Shared.Events;

namespace OmniCard.Collection.Events;

public enum RecurrenceFrequency
{
    Weekly,
    BiWeekly,
    Monthly,
}

/// <summary>The dates, zones and deadlines of store events. Dates repeat in the store's local time, so a Friday 18:00
/// event stays at 18:00 when the clocks change.</summary>
public static class EventSchedule
{
    /// <summary>The most dates one repeating event makes (two years of weeks).</summary>
    public const int MaxOccurrences = 104;

    /// <summary>The zone with this IANA (or Windows) id, or null when there is none.</summary>
    public static TimeZoneInfo? Zone(string? id) =>
        !string.IsNullOrWhiteSpace(id) && TimeZoneInfo.TryFindSystemTimeZoneById(id.Trim(), out var zone) ? zone : null;

    /// <summary>A zone's IANA id, which browsers and Google Calendar understand.</summary>
    public static string IanaId(TimeZoneInfo zone) =>
        zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";

    /// <summary>A local wall time in UTC. One the clocks skip in spring moves on by the skipped hour.</summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            // The offset just before the jump puts it right after the gap.
            var before = zone.GetUtcOffset(local.AddHours(-3));
            return DateTime.SpecifyKind(local - before, DateTimeKind.Utc);
        }
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone), DateTimeKind.Unspecified);

    /// <summary>
    /// The local starts of a repeating event, the first included: <paramref name="count"/> of them, or as many as start
    /// on or before <paramref name="until"/>. Monthly keeps the day of the month (the last day of a shorter month).
    /// </summary>
    /// <exception cref="ArgumentException">Neither or both ends given, or too many dates.</exception>
    public static IReadOnlyList<DateTime> Occurrences(DateTime firstLocal, RecurrenceFrequency frequency, int? count, DateOnly? until)
    {
        if (count is null == until is null)
            throw new ArgumentException("Say how many times the event repeats, or until when.");
        if (count is < 1 or > MaxOccurrences)
            throw new ArgumentException($"An event repeats 1 to {MaxOccurrences} times.");
        if (until is DateOnly end && end < DateOnly.FromDateTime(firstLocal))
            throw new ArgumentException("The last date is before the first.");
        var dates = new List<DateTime>();
        for (var i = 0; count is null || i < count; i++)
        {
            var next = frequency switch
            {
                RecurrenceFrequency.Weekly => firstLocal.AddDays(7 * i),
                RecurrenceFrequency.BiWeekly => firstLocal.AddDays(14 * i),
                _ => firstLocal.AddMonths(i), // from the first, so Jan 31 → Feb 28 → Mar 31
            };
            if (until is DateOnly last && DateOnly.FromDateTime(next) > last) break;
            if (dates.Count == MaxOccurrences)
                throw new ArgumentException($"An event repeats at most {MaxOccurrences} times: pick an earlier last date.");
            dates.Add(next);
        }
        return dates;
    }

    /// <summary>Until when an unpaid seat taken <paramref name="now"/> is kept: the event's hold, but never past the time
    /// check-in closes. After that (staff signing up someone at the door) at most until the event ends.</summary>
    public static DateTime HoldUntil(StoreEvent storeEvent, DateTime now)
    {
        var held = now.AddHours(storeEvent.ReservationHoldHours);
        var limit = now < storeEvent.CheckInClosesAt ? storeEvent.CheckInClosesAt : storeEvent.EndsAt;
        return held < limit ? held : limit;
    }
}
