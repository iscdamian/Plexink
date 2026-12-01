using PlexInk.Core.Domain;
using PlexInk.Core.Scheduling;

namespace PlexInk.Tests.Unit;

public sealed class SlotEngineTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly Guid Home = Guid.NewGuid();
    private static readonly Guid Guest = Guid.NewGuid();

    private static AvailabilityRule Rule(Guid location, DayOfWeek day, int from, int to, DateOnly? validFrom = null, DateOnly? validUntil = null) =>
        new() { LocationId = location, Day = day, StartTime = new TimeOnly(from, 0), EndTime = new TimeOnly(to, 0), ValidFrom = validFrom, ValidUntil = validUntil };

    private static SlotQuery Query(int duration = 60, int before = 0, int after = 0, int step = 60) =>
        new(duration, before, after, step, DateTimeOffset.MinValue, DateTimeOffset.MaxValue);

    private static List<Slot> SlotsOn(DateOnly date, IReadOnlyList<AvailabilityRule> rules, IReadOnlyList<BusyInterval>? busy = null, SlotQuery? query = null)
    {
        var zones = new Dictionary<Guid, TimeZoneInfo> { [Home] = Chicago, [Guest] = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City") };
        return SlotEngine.Compute(SlotEngine.WindowsFor(date, rules, zones), busy ?? [], query ?? Query());
    }

    [Fact]
    public void Spring_forward_day_skips_missing_hour_and_keeps_utc_spacing()
    {
        // 2026-03-08: 02:00 CST jumps to 03:00 CDT in America/Chicago.
        var date = new DateOnly(2026, 3, 8);
        var slots = SlotsOn(date, [Rule(Home, DayOfWeek.Sunday, 0, 5)]);

        Assert.Equal(["00:00", "01:00", "03:00", "04:00"], slots.Select(s => TimeZones.ToLocal(s.StartsAt, Chicago).ToString("HH:mm")));
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 6, 0, 0, TimeSpan.Zero), slots[0].StartsAt);
        Assert.All(slots, s => Assert.Equal(TimeSpan.FromHours(1), s.EndsAt - s.StartsAt));
    }

    [Fact]
    public void Fall_back_day_offers_one_more_real_hour_without_duplicates()
    {
        // 2026-11-01: 02:00 CDT falls back to 01:00 CST; 00:00–04:00 local is five real hours.
        var date = new DateOnly(2026, 11, 1);
        var slots = SlotsOn(date, [Rule(Home, DayOfWeek.Sunday, 0, 4)]);

        Assert.Equal(5, slots.Count);
        Assert.Equal(slots.Count, slots.Select(s => s.StartsAt).Distinct().Count());
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 5, 0, 0, TimeSpan.Zero), slots[0].StartsAt);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero), slots[^1].StartsAt);
    }

    [Fact]
    public void Busy_intervals_and_buffers_remove_overlapping_slots()
    {
        var date = new DateOnly(2026, 6, 1); // Monday
        var busyStart = TimeZones.ToInstant(date, new TimeOnly(12, 0), Chicago);
        var slots = SlotsOn(date, [Rule(Home, DayOfWeek.Monday, 10, 16)], [new BusyInterval(busyStart, busyStart.AddHours(1))], Query(after: 30));

        // 11:00 + 60m + 30m buffer runs into 12:00; 12:00 is busy. Cleanup buffers may run past closing (15:00 fits).
        Assert.Equal(["10:00", "13:00", "14:00", "15:00"], slots.Select(s => TimeZones.ToLocal(s.StartsAt, Chicago).ToString("HH:mm")));
    }

    [Fact]
    public void Trip_rules_replace_base_hours_on_covered_dates_only()
    {
        var trip = Rule(Guest, DayOfWeek.Wednesday, 12, 14, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 7));
        var rules = new[] { Rule(Home, DayOfWeek.Wednesday, 10, 12), trip };

        var during = SlotsOn(new DateOnly(2026, 6, 3), rules);
        var after = SlotsOn(new DateOnly(2026, 6, 10), rules);

        Assert.All(during, s => Assert.Equal(Guest, s.LocationId));
        Assert.Equal(2, during.Count);
        Assert.All(after, s => Assert.Equal(Home, s.LocationId));
        Assert.Equal(2, after.Count);
    }

    [Fact]
    public void Notice_and_horizon_bound_the_offered_starts()
    {
        var date = new DateOnly(2026, 6, 1);
        var earliest = TimeZones.ToInstant(date, new TimeOnly(11, 0), Chicago);
        var latest = TimeZones.ToInstant(date, new TimeOnly(13, 0), Chicago);
        var slots = SlotsOn(date, [Rule(Home, DayOfWeek.Monday, 9, 17)], query: new SlotQuery(60, 0, 0, 60, earliest, latest));

        Assert.Equal(["11:00", "12:00", "13:00"], slots.Select(s => TimeZones.ToLocal(s.StartsAt, Chicago).ToString("HH:mm")));
    }
}
