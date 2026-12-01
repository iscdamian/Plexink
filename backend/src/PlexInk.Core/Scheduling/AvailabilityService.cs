using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;

namespace PlexInk.Core.Scheduling;

public sealed record SlotDto(Guid LocationId, string LocationName, string City, DateOnly Date, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string TimeZone);

public sealed class AvailabilityService(PlexInkDbContext db, TimeProvider clock)
{
    public const int MaxRangeDays = 62;

    public async Task<List<SlotDto>> GetSlotsAsync(Artist artist, ServiceOffering service, Guid? locationId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber > MaxRangeDays)
        {
            throw AppException.Validation("to", $"Choose a range of at most {MaxRangeDays} days.");
        }

        var locations = await db.Locations.AsNoTracking()
            .Where(l => l.ArtistId == artist.Id && l.IsActive && (locationId == null || l.Id == locationId))
            .ToListAsync(cancellationToken);
        var zones = locations.ToDictionary(l => l.Id, l => TimeZones.Get(l.TimeZone));
        var rules = await db.AvailabilityRules.AsNoTracking().Where(r => r.ArtistId == artist.Id).ToListAsync(cancellationToken);
        if (locationId is not null)
        {
            // Travel still overrides: a trip elsewhere hides this location's base hours on those dates.
            rules = rules.Where(r => r.LocationId == locationId || SlotEngine.IsTrip(r)).ToList();
        }

        var windows = new List<WorkWindow>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            windows.AddRange(SlotEngine.WindowsFor(date, rules, zones));
        }

        var now = clock.GetUtcNow();
        var rangeStart = new DateTimeOffset(from.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var rangeEnd = new DateTimeOffset(to.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var busy = await BusyAsync(artist.Id, rangeStart, rangeEnd, now, null, cancellationToken);
        var query = new SlotQuery(
            service.DurationMinutes,
            service.BufferBeforeMinutes,
            service.BufferAfterMinutes,
            artist.SlotStepMinutes,
            now.AddMinutes(service.MinLeadMinutes),
            now.AddDays(service.MaxHorizonDays));
        var byId = locations.ToDictionary(l => l.Id);
        return SlotEngine.Compute(windows, busy, query)
            .Select(s => new SlotDto(s.LocationId, byId[s.LocationId].Name, byId[s.LocationId].City ?? string.Empty, s.LocalDate, s.StartsAt, s.EndsAt, byId[s.LocationId].TimeZone))
            .ToList();
    }

    /// <summary>Blocks and occupying appointments (live holds and confirmed) overlapping the range.</summary>
    public async Task<List<BusyInterval>> BusyAsync(Guid artistId, DateTimeOffset from, DateTimeOffset until, DateTimeOffset now, Guid? ignoreAppointmentId, CancellationToken cancellationToken)
    {
        var blocks = await db.TimeBlocks.AsNoTracking()
            .Where(b => b.ArtistId == artistId && b.StartsAt < until && b.EndsAt > from)
            .Select(b => new BusyInterval(b.StartsAt, b.EndsAt))
            .ToListAsync(cancellationToken);
        var appointments = await db.Appointments.AsNoTracking()
            .Where(a => a.ArtistId == artistId && a.OccupiedFrom < until && a.OccupiedUntil > from && a.Id != ignoreAppointmentId
                && (a.Status == AppointmentStatus.Confirmed || (a.Status == AppointmentStatus.Pending && (a.HoldExpiresAt == null || a.HoldExpiresAt > now))))
            .Select(a => new BusyInterval(a.OccupiedFrom, a.OccupiedUntil))
            .ToListAsync(cancellationToken);
        return [.. blocks, .. appointments];
    }

    public async Task<bool> OverlapsBlockAsync(Guid artistId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken) =>
        await db.TimeBlocks.AnyAsync(b => b.ArtistId == artistId && b.StartsAt < until && b.EndsAt > from, cancellationToken);
}
