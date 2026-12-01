using PlexInk.Core.Domain;

namespace PlexInk.Core.Scheduling;

/// <summary>A local working window on one date at one location.</summary>
public sealed record WorkWindow(Guid LocationId, DateOnly Date, TimeOnly Start, TimeOnly End, TimeZoneInfo TimeZone);

public sealed record BusyInterval(DateTimeOffset From, DateTimeOffset Until);

public sealed record SlotQuery(int DurationMinutes, int BufferBeforeMinutes, int BufferAfterMinutes, int StepMinutes, DateTimeOffset EarliestStart, DateTimeOffset LatestStart);

public sealed record Slot(Guid LocationId, DateOnly LocalDate, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>
/// Pure availability math: slots = working windows − blocks − occupied appointments (with buffers), respecting
/// minimum notice and booking horizon. No I/O; fully unit-testable.
/// </summary>
public static class SlotEngine
{
    /// <summary>Resolves which rules apply on a date: trip (dated) rules override base weekly hours for every date they cover.</summary>
    public static IEnumerable<WorkWindow> WindowsFor(DateOnly date, IReadOnlyList<AvailabilityRule> rules, IReadOnlyDictionary<Guid, TimeZoneInfo> locationZones)
    {
        var trip = rules.Where(r => IsTrip(r) && Covers(r, date)).ToList();
        var applicable = trip.Count > 0 ? trip : rules.Where(r => !IsTrip(r));
        foreach (var rule in applicable.Where(r => r.Day == date.DayOfWeek && r.EndTime > r.StartTime))
        {
            if (locationZones.TryGetValue(rule.LocationId, out var tz))
            {
                yield return new WorkWindow(rule.LocationId, date, rule.StartTime, rule.EndTime, tz);
            }
        }
    }

    public static bool IsTrip(AvailabilityRule rule) => rule.ValidFrom is not null || rule.ValidUntil is not null;

    public static bool Covers(AvailabilityRule rule, DateOnly date) =>
        (rule.ValidFrom is null || rule.ValidFrom <= date) && (rule.ValidUntil is null || date <= rule.ValidUntil);

    public static List<Slot> Compute(IEnumerable<WorkWindow> windows, IReadOnlyList<BusyInterval> busy, SlotQuery query)
    {
        var duration = TimeSpan.FromMinutes(query.DurationMinutes);
        var before = TimeSpan.FromMinutes(query.BufferBeforeMinutes);
        var after = TimeSpan.FromMinutes(query.BufferAfterMinutes);
        var step = TimeSpan.FromMinutes(Math.Max(5, query.StepMinutes));
        var slots = new List<Slot>();
        var seen = new HashSet<DateTimeOffset>();

        foreach (var window in windows)
        {
            var windowStart = TimeZones.ToInstant(window.Date, window.Start, window.TimeZone);
            var windowEnd = TimeZones.ToInstant(window.Date, window.End, window.TimeZone);
            for (var start = windowStart; start + duration <= windowEnd; start += step)
            {
                if (start < query.EarliestStart || start > query.LatestStart)
                {
                    continue;
                }

                var occupiedFrom = start - before;
                var occupiedUntil = start + duration + after;
                if (busy.Any(b => b.From < occupiedUntil && occupiedFrom < b.Until))
                {
                    continue;
                }

                if (seen.Add(start))
                {
                    slots.Add(new Slot(window.LocationId, window.Date, start, start + duration));
                }
            }
        }

        slots.Sort((a, b) => a.StartsAt.CompareTo(b.StartsAt));
        return slots;
    }
}
