using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Media;
using PlexInk.Core.Persistence;
using PlexInk.Core.Scheduling;

namespace PlexInk.Core.Artists;

public sealed record PublicService(Guid Id, ServiceKind Kind, string Title, string? Description, int DurationMinutes, BookingMode BookingMode, DepositKind DepositKind, long DepositValue, long? PriceMinor);

public sealed record PublicLocation(Guid Id, string Name, string? City, string Country, string TimeZone);

public sealed record PublicTrip(Guid LocationId, string LocationName, string? City, DateOnly? From, DateOnly? Until, string? Label);

public sealed record PublicArtistDto(
    string Slug,
    string DisplayName,
    string? Bio,
    string? InstagramHandle,
    string Country,
    string Currency,
    Language Language,
    string ThemeKey,
    string? CustomCss,
    bool AcceptingRequests,
    IReadOnlyList<PortfolioItemDto> Portfolio,
    IReadOnlyList<PublicService> Services,
    IReadOnlyList<PublicLocation> Locations,
    IReadOnlyList<PublicTrip> Trips);

public sealed class PublicProfileService(PlexInkDbContext db, MediaService media, AvailabilityService availability, TimeProvider clock)
{
    public async Task<PublicArtistDto> GetAsync(string slug, CancellationToken cancellationToken)
    {
        var artist = await db.PublicArtistAsync(slug, cancellationToken);
        var services = await db.Services.AsNoTracking().Where(s => s.ArtistId == artist.Id && s.Active).OrderBy(s => s.SortOrder).ThenBy(s => s.CreatedAt)
            .Select(s => new PublicService(s.Id, s.Kind, s.Title, s.Description, s.DurationMinutes, s.BookingMode, s.DepositKind, s.DepositValue, s.PriceMinor))
            .ToListAsync(cancellationToken);
        var locations = await db.Locations.AsNoTracking().Where(l => l.ArtistId == artist.Id && l.IsActive).OrderBy(l => l.CreatedAt).ToListAsync(cancellationToken);
        var today = TimeZones.LocalDate(clock.GetUtcNow(), TimeZones.Get(artist.TimeZone));
        var tripRules = await db.AvailabilityRules.AsNoTracking()
            .Where(r => r.ArtistId == artist.Id && (r.ValidFrom != null || r.ValidUntil != null) && (r.ValidUntil == null || r.ValidUntil >= today))
            .ToListAsync(cancellationToken);
        var byId = locations.ToDictionary(l => l.Id);
        var trips = tripRules
            .Where(r => byId.ContainsKey(r.LocationId))
            .GroupBy(r => (r.LocationId, r.ValidFrom, r.ValidUntil, r.Label))
            .Select(g => new PublicTrip(g.Key.LocationId, byId[g.Key.LocationId].Name, byId[g.Key.LocationId].City, g.Key.ValidFrom, g.Key.ValidUntil, g.Key.Label))
            .OrderBy(t => t.From)
            .ToList();

        return new PublicArtistDto(
            artist.Slug,
            artist.DisplayName,
            artist.Bio,
            artist.InstagramHandle,
            artist.Country,
            artist.Currency,
            artist.Language,
            artist.ThemeKey,
            artist.CustomCssEntitled ? artist.CustomCssPublished : null,
            artist.AcceptingRequests,
            await media.ListPortfolioAsync(artist.Id, cancellationToken),
            services,
            locations.Select(l => new PublicLocation(l.Id, l.Name, l.City, l.Country, l.TimeZone)).ToList(),
            trips);
    }

    public async Task<List<SlotDto>> GetSlotsAsync(string slug, Guid serviceId, Guid? locationId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var artist = await db.PublicArtistAsync(slug, cancellationToken);
        var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId && s.ArtistId == artist.Id && s.Active, cancellationToken)
            ?? throw AppException.NotFound("Service");
        if (service.BookingMode == BookingMode.RequestOnly)
        {
            return [];
        }

        return await availability.GetSlotsAsync(artist, service, locationId, from, to, cancellationToken);
    }
}
