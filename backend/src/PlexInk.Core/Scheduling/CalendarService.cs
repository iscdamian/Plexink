using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;

namespace PlexInk.Core.Scheduling;

public sealed record BlockRequest(DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, DateOnly? StartDate, DateOnly? EndDate, bool AllDay, string? Title);

public sealed record BlockDto(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool AllDay, string? Title, BlockSource Source, Guid? IcalFeedId);

public sealed record BlockResult(BlockDto Block, IReadOnlyList<Guid> ConflictingAppointmentIds);

public sealed record AgendaResponse(IReadOnlyList<AppointmentDto> Appointments, IReadOnlyList<BlockDto> Blocks, IReadOnlyList<Guid> ConflictingAppointmentIds);

/// <summary>Blocked time (days off, travel days, personal events) and the artist's agenda view.</summary>
public sealed class CalendarService(PlexInkDbContext db, BookingService bookings, TimeProvider clock)
{
    public async Task<AgendaResponse> GetAgendaAsync(Guid userId, DateTimeOffset from, DateTimeOffset to, bool includeInactive, CancellationToken cancellationToken)
    {
        if (to <= from || (to - from).TotalDays > AvailabilityService.MaxRangeDays)
        {
            throw AppException.Validation("to", $"Choose a range of at most {AvailabilityService.MaxRangeDays} days.");
        }

        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var appointments = await bookings.QueryAsync(
            artist.Id,
            a => a.StartsAt < to && a.EndsAt > from && (includeInactive || a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed
                || a.Status == AppointmentStatus.Completed || a.Status == AppointmentStatus.NoShow),
            cancellationToken);
        var blocks = await db.TimeBlocks.AsNoTracking()
            .Where(b => b.ArtistId == artist.Id && b.StartsAt < to && b.EndsAt > from)
            .OrderBy(b => b.StartsAt).Take(2000)
            .ToListAsync(cancellationToken);
        var conflicts = appointments
            .Where(a => a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed)
            .Where(a => blocks.Any(b => b.StartsAt < a.OccupiedUntil && a.OccupiedFrom < b.EndsAt))
            .Select(a => a.Id).ToList();
        return new AgendaResponse(appointments, blocks.Select(ToDto).ToList(), conflicts);
    }

    public async Task<BlockResult> CreateBlockAsync(Guid userId, BlockRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        DateTimeOffset start, end;
        if (request.AllDay)
        {
            if (request.StartDate is not { } startDate)
            {
                throw AppException.Validation("startDate", "Choose the first day.");
            }

            var endDate = request.EndDate ?? startDate;
            if (endDate < startDate || endDate.DayNumber - startDate.DayNumber > 366)
            {
                throw AppException.Validation("endDate", "The last day must be on or after the first day (at most a year).");
            }

            var tz = TimeZones.Get(artist.TimeZone);
            start = TimeZones.ToInstant(startDate, TimeOnly.MinValue, tz);
            end = TimeZones.ToInstant(endDate.AddDays(1), TimeOnly.MinValue, tz);
        }
        else
        {
            if (request.StartsAt is not { } s || request.EndsAt is not { } e || e <= s || (e - s).TotalDays > 366)
            {
                throw AppException.Validation("endsAt", "The end must be after the start.");
            }

            start = s.ToUniversalTime();
            end = e.ToUniversalTime();
        }

        var title = request.Title?.Trim();
        if (title is { Length: > 200 })
        {
            throw AppException.Validation("title", "Use at most 200 characters.");
        }

        var block = new TimeBlock
        {
            ArtistId = artist.Id,
            StartsAt = start,
            EndsAt = end,
            AllDay = request.AllDay,
            Title = string.IsNullOrEmpty(title) ? null : title,
            Source = BlockSource.Manual,
            CreatedAt = clock.GetUtcNow(),
        };
        db.TimeBlocks.Add(block);
        await db.SaveChangesAsync(cancellationToken);
        return new BlockResult(ToDto(block), await ConflictsAsync(artist.Id, start, end, cancellationToken));
    }

    public async Task DeleteBlockAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var deleted = await db.TimeBlocks.Where(b => b.Id == id && b.ArtistId == artist.Id && b.Source == BlockSource.Manual).ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            throw AppException.NotFound("Block");
        }
    }

    /// <summary>Active bookings overlapping a period (blocks never cancel bookings; the artist decides).</summary>
    public async Task<List<Guid>> ConflictsAsync(Guid artistId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken) =>
        await db.Appointments.AsNoTracking()
            .Where(a => a.ArtistId == artistId && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)
                && a.OccupiedFrom < until && a.OccupiedUntil > from)
            .Select(a => a.Id).ToListAsync(cancellationToken);

    public static BlockDto ToDto(TimeBlock b) => new(b.Id, b.StartsAt, b.EndsAt, b.AllDay, b.Title, b.Source, b.IcalFeedId);
}
