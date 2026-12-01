using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;
using PlexInk.Core.Scheduling;

namespace PlexInk.Core.Artists;

public sealed record CreateProfileRequest(string? Slug, string? DisplayName, string? Country, string? TimeZone, Language? Language, string? City);

public sealed record UpdateProfileRequest(
    string? Slug,
    string? DisplayName,
    string? Bio,
    string? InstagramHandle,
    string? Country,
    string? Currency,
    string? TimeZone,
    Language? Language,
    string? ThemeKey,
    RequestView? PreferredRequestView,
    int? DeclineNotifyDelayMinutes,
    int? ApprovalHoldHours,
    int? SlotStepMinutes,
    bool? AcceptingRequests);

public sealed record ArtistProfileDto(
    Guid Id,
    string Slug,
    string DisplayName,
    string? Bio,
    string? InstagramHandle,
    string Country,
    string Currency,
    string TimeZone,
    Language Language,
    string ThemeKey,
    string? CustomCssDraft,
    string? CustomCssPublished,
    bool CustomCssEntitled,
    RequestView PreferredRequestView,
    int DeclineNotifyDelayMinutes,
    int ApprovalHoldHours,
    int SlotStepMinutes,
    bool AcceptingRequests);

public sealed record LocationRequest(string? Name, string? Address, string? City, string? Country, string? TimeZone, bool? IsActive);

public sealed record LocationDto(Guid Id, string Name, string? Address, string? City, string Country, string TimeZone, bool IsActive);

public sealed record RuleDto(Guid? Id, Guid LocationId, DayOfWeek Day, TimeOnly StartTime, TimeOnly EndTime, DateOnly? ValidFrom, DateOnly? ValidUntil, string? Label);

public sealed record ServiceRequest(
    ServiceKind Kind,
    string? Title,
    string? Description,
    int DurationMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    int MinLeadMinutes,
    int MaxHorizonDays,
    BookingMode BookingMode,
    DepositKind DepositKind,
    long DepositValue,
    long? PriceMinor,
    bool Active,
    int SortOrder);

public sealed record ServiceDto(
    Guid Id,
    ServiceKind Kind,
    string Title,
    string? Description,
    int DurationMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    int MinLeadMinutes,
    int MaxHorizonDays,
    BookingMode BookingMode,
    DepositKind DepositKind,
    long DepositValue,
    long? PriceMinor,
    bool Active,
    int SortOrder);

public sealed record CssResult(string? Draft, string? Published, bool Entitled);

/// <summary>Artist profile, theme/CSS, locations, weekly hours and trips, and services.</summary>
public sealed partial class ArtistService(PlexInkDbContext db, TimeProvider clock)
{
    public static readonly IReadOnlySet<string> ReservedSlugs = new HashSet<string>(StringComparer.Ordinal)
    {
        "api", "app", "auth", "c", "admin", "login", "signin", "signup", "settings", "help", "about", "terms", "privacy", "static", "assets", "health", "plexink", "www", "book", "request",
    };

    public async Task<ArtistProfileDto> CreateProfileAsync(Guid userId, CreateProfileRequest request, CancellationToken cancellationToken)
    {
        if (await db.Artists.AnyAsync(a => a.UserId == userId, cancellationToken))
        {
            throw AppException.Conflict("You already have an artist profile.");
        }

        var v = new Validator();
        var slug = ValidateSlug(v, request.Slug);
        var name = v.Text(request.DisplayName, "displayName", 80, required: true);
        var country = request.Country is "US" or "MX" ? request.Country : null;
        v.Check(country is not null, "country", "Choose United States or Mexico.");
        v.Check(TimeZones.IsValid(request.TimeZone), "timeZone", "Choose your time zone.");
        var city = v.Text(request.City, "city", 80);
        v.ThrowIfInvalid();

        var now = clock.GetUtcNow();
        var language = request.Language ?? (country == "MX" ? Language.Es : Language.En);
        var artist = new Artist
        {
            UserId = userId,
            Slug = slug!,
            DisplayName = name!,
            Country = country!,
            Currency = country == "MX" ? "MXN" : "USD",
            TimeZone = request.TimeZone!,
            Language = language,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Artists.Add(artist);

        // Sensible defaults so the booking page works right after sign-up; everything is editable.
        var studio = new Location { ArtistId = artist.Id, Name = language == Language.Es ? "Estudio" : "Studio", City = city, Country = country!, TimeZone = artist.TimeZone, CreatedAt = now };
        db.Locations.Add(studio);
        foreach (var day in new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
        {
            db.AvailabilityRules.Add(new AvailabilityRule { ArtistId = artist.Id, LocationId = studio.Id, Day = day, StartTime = new TimeOnly(11, 0), EndTime = new TimeOnly(19, 0) });
        }

        db.Services.Add(new ServiceOffering
        {
            ArtistId = artist.Id,
            Kind = ServiceKind.Consultation,
            Title = language == Language.Es ? "Consulta" : "Consultation",
            DurationMinutes = 30,
            BufferAfterMinutes = 0,
            MinLeadMinutes = 12 * 60,
            MaxHorizonDays = 60,
            BookingMode = BookingMode.ApprovalRequired,
            DepositKind = DepositKind.None,
            CreatedAt = now,
            UpdatedAt = now,
        });
        db.Services.Add(new ServiceOffering
        {
            ArtistId = artist.Id,
            Kind = ServiceKind.TattooSession,
            Title = language == Language.Es ? "Tatuaje (solicitud)" : "Tattoo (request)",
            DurationMinutes = 180,
            BufferBeforeMinutes = 15,
            BufferAfterMinutes = 15,
            MinLeadMinutes = 24 * 60,
            MaxHorizonDays = 120,
            BookingMode = BookingMode.RequestOnly,
            DepositKind = DepositKind.Percent,
            DepositValue = 20,
            CreatedAt = now,
            UpdatedAt = now,
            SortOrder = 1,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            throw AppException.Validation("slug", "That link is taken. Try another.");
        }

        return ToDto(artist);
    }

    public async Task<ArtistProfileDto> GetProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        ToDto(await db.RequireArtistAsync(userId, cancellationToken));

    public async Task<ArtistProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken, tracking: true);
        var v = new Validator();
        if (request.Slug is not null && request.Slug.Trim().ToLowerInvariant() != artist.Slug)
        {
            artist.Slug = ValidateSlug(v, request.Slug) ?? artist.Slug;
        }

        if (request.DisplayName is not null)
        {
            artist.DisplayName = v.Text(request.DisplayName, "displayName", 80, required: true) ?? artist.DisplayName;
        }

        if (request.Bio is not null)
        {
            artist.Bio = v.Text(request.Bio, "bio", 2000);
        }

        if (request.InstagramHandle is not null)
        {
            var handle = v.Text(request.InstagramHandle.TrimStart('@'), "instagramHandle", 60);
            v.Check(handle is null || InstagramPattern().IsMatch(handle), "instagramHandle", "Use only letters, numbers, dots and underscores.");
            artist.InstagramHandle = handle;
        }

        if (request.Country is not null)
        {
            v.Check(request.Country is "US" or "MX", "country", "Choose United States or Mexico.");
            artist.Country = request.Country;
        }

        if (request.Currency is not null)
        {
            v.Check(Money.IsCurrency(request.Currency), "currency", "Choose USD or MXN.");
            artist.Currency = request.Currency;
        }

        if (request.TimeZone is not null)
        {
            v.Check(TimeZones.IsValid(request.TimeZone), "timeZone", "Choose a valid time zone.");
            artist.TimeZone = request.TimeZone;
        }

        if (request.ThemeKey is not null)
        {
            v.Check(Themes.IsValid(request.ThemeKey), "themeKey", "Choose one of the available themes.");
            artist.ThemeKey = request.ThemeKey;
        }

        if (request.DeclineNotifyDelayMinutes is { } delay)
        {
            v.Check(delay is >= 0 and <= 24 * 60, "declineNotifyDelayMinutes", "Use 0 to 1440 minutes.");
            artist.DeclineNotifyDelayMinutes = delay;
        }

        if (request.ApprovalHoldHours is { } hold)
        {
            v.Check(hold is >= 1 and <= 168, "approvalHoldHours", "Use 1 to 168 hours.");
            artist.ApprovalHoldHours = hold;
        }

        if (request.SlotStepMinutes is { } step)
        {
            v.Check(step is 15 or 30 or 60, "slotStepMinutes", "Use 15, 30 or 60 minutes.");
            artist.SlotStepMinutes = step;
        }

        artist.Language = request.Language ?? artist.Language;
        artist.PreferredRequestView = request.PreferredRequestView ?? artist.PreferredRequestView;
        artist.AcceptingRequests = request.AcceptingRequests ?? artist.AcceptingRequests;
        v.ThrowIfInvalid();
        artist.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            throw AppException.Validation("slug", "That link is taken. Try another.");
        }

        return ToDto(artist);
    }

    // ---------------- Custom CSS (paid add-on) ----------------

    public async Task<CssResult> SaveCssDraftAsync(Guid userId, string? css, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken, tracking: true);
        artist.CustomCssDraft = CustomCssSanitizer.Sanitize(css);
        artist.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return new CssResult(artist.CustomCssDraft, artist.CustomCssPublished, artist.CustomCssEntitled);
    }

    public async Task<CssResult> PublishCssAsync(Guid userId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken, tracking: true);
        if (!artist.CustomCssEntitled)
        {
            throw new AppException(ErrorCodes.EntitlementRequired, 402, "Custom CSS is a paid add-on", "Custom CSS costs USD 3/month. Contact PlexInk to enable it.");
        }

        artist.CustomCssPublished = CustomCssSanitizer.Sanitize(artist.CustomCssDraft);
        artist.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return new CssResult(artist.CustomCssDraft, artist.CustomCssPublished, artist.CustomCssEntitled);
    }

    /// <summary>Operator command (pilot billing is manual). Revoking keeps the CSS but stops serving it.</summary>
    public async Task<bool> SetCssEntitlementAsync(string slug, bool entitled, CancellationToken cancellationToken)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        return await db.Artists.Where(a => a.Slug == normalized)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CustomCssEntitled, entitled).SetProperty(a => a.UpdatedAt, clock.GetUtcNow()), cancellationToken) > 0;
    }

    // ---------------- Locations ----------------

    public async Task<List<LocationDto>> ListLocationsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        return await db.Locations.AsNoTracking().Where(l => l.ArtistId == artist.Id).OrderBy(l => l.CreatedAt)
            .Select(l => new LocationDto(l.Id, l.Name, l.Address, l.City, l.Country, l.TimeZone, l.IsActive)).ToListAsync(cancellationToken);
    }

    public async Task<LocationDto> SaveLocationAsync(Guid userId, Guid? id, LocationRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var v = new Validator();
        var name = v.Text(request.Name, "name", 80, required: true);
        var address = v.Text(request.Address, "address", 300);
        var city = v.Text(request.City, "city", 80);
        v.Check(request.Country is null || (request.Country.Length == 2 && request.Country.All(char.IsAsciiLetterUpper)), "country", "Use a 2-letter country code.");
        v.Check(request.TimeZone is null || TimeZones.IsValid(request.TimeZone), "timeZone", "Choose a valid time zone.");
        v.ThrowIfInvalid();

        Location location;
        if (id is null)
        {
            if (await db.Locations.CountAsync(l => l.ArtistId == artist.Id, cancellationToken) >= 50)
            {
                throw AppException.Validation("name", "You can have up to 50 locations.");
            }

            location = new Location { ArtistId = artist.Id, CreatedAt = clock.GetUtcNow() };
            db.Locations.Add(location);
        }
        else
        {
            location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id && l.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Location");
        }

        location.Name = name!;
        location.Address = address;
        location.City = city;
        location.Country = request.Country ?? artist.Country;
        location.TimeZone = request.TimeZone ?? artist.TimeZone;
        location.IsActive = request.IsActive ?? true;
        await db.SaveChangesAsync(cancellationToken);
        return new LocationDto(location.Id, location.Name, location.Address, location.City, location.Country, location.TimeZone, location.IsActive);
    }

    /// <summary>Deletes an unused location, or deactivates it when bookings reference it.</summary>
    public async Task DeleteLocationAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id && l.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Location");
        if (await db.Appointments.AnyAsync(a => a.LocationId == id, cancellationToken))
        {
            location.IsActive = false;
            await db.AvailabilityRules.Where(r => r.LocationId == id).ExecuteDeleteAsync(cancellationToken);
        }
        else
        {
            db.Locations.Remove(location);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    // ---------------- Weekly hours and trips ----------------

    public async Task<List<RuleDto>> ListRulesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        return await db.AvailabilityRules.AsNoTracking().Where(r => r.ArtistId == artist.Id)
            .OrderBy(r => r.ValidFrom).ThenBy(r => r.Day).ThenBy(r => r.StartTime)
            .Select(r => new RuleDto(r.Id, r.LocationId, r.Day, r.StartTime, r.EndTime, r.ValidFrom, r.ValidUntil, r.Label))
            .ToListAsync(cancellationToken);
    }

    /// <summary>Replaces the whole rule set (weekly hours plus trips) atomically.</summary>
    public async Task<List<RuleDto>> ReplaceRulesAsync(Guid userId, IReadOnlyList<RuleDto> rules, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        if (rules.Count > 300)
        {
            throw AppException.Validation("rules", "Too many rules (max 300).");
        }

        var locationIds = await db.Locations.Where(l => l.ArtistId == artist.Id).Select(l => l.Id).ToListAsync(cancellationToken);
        var v = new Validator();
        for (var i = 0; i < rules.Count; i++)
        {
            var r = rules[i];
            v.Check(locationIds.Contains(r.LocationId), $"rules[{i}].locationId", "Choose one of your locations.");
            v.Check(r.EndTime > r.StartTime, $"rules[{i}].endTime", "End must be after start.");
            v.Check(r.ValidFrom is null || r.ValidUntil is null || r.ValidFrom <= r.ValidUntil, $"rules[{i}].validUntil", "The trip must end on or after it starts.");
            v.Check(r.Label is null || r.Label.Length <= 80, $"rules[{i}].label", "Use at most 80 characters.");
        }

        v.ThrowIfInvalid();
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.AvailabilityRules.Where(r => r.ArtistId == artist.Id).ExecuteDeleteAsync(cancellationToken);
        foreach (var r in rules)
        {
            db.AvailabilityRules.Add(new AvailabilityRule
            {
                ArtistId = artist.Id,
                LocationId = r.LocationId,
                Day = r.Day,
                StartTime = r.StartTime,
                EndTime = r.EndTime,
                ValidFrom = r.ValidFrom,
                ValidUntil = r.ValidUntil,
                Label = string.IsNullOrWhiteSpace(r.Label) ? null : r.Label.Trim(),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return await ListRulesAsync(userId, cancellationToken);
    }

    // ---------------- Services ----------------

    public async Task<List<ServiceDto>> ListServicesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var services = await db.Services.AsNoTracking().Where(s => s.ArtistId == artist.Id).OrderBy(s => s.SortOrder).ThenBy(s => s.CreatedAt).ToListAsync(cancellationToken);
        return services.Select(ToDto).ToList();
    }

    public async Task<ServiceDto> SaveServiceAsync(Guid userId, Guid? id, ServiceRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var v = new Validator();
        var title = v.Text(request.Title, "title", 80, required: true);
        var description = v.Text(request.Description, "description", 1000);
        v.Check(request.DurationMinutes is >= 15 and <= BookingService.MaxDurationMinutes, "durationMinutes", "Use 15 minutes to 14 hours.");
        v.Check(request.BufferBeforeMinutes is >= 0 and <= 240, "bufferBeforeMinutes", "Use 0 to 240 minutes.");
        v.Check(request.BufferAfterMinutes is >= 0 and <= 240, "bufferAfterMinutes", "Use 0 to 240 minutes.");
        v.Check(request.MinLeadMinutes is >= 0 and <= 60 * 24 * 60, "minLeadMinutes", "Use up to 60 days.");
        v.Check(request.MaxHorizonDays is >= 1 and <= 365, "maxHorizonDays", "Use 1 to 365 days.");
        v.Check(request.PriceMinor is null or (>= 0 and <= Money.MaxMinor), "priceMinor", "Enter a valid price.");
        v.Check(request.DepositKind != DepositKind.Percent || request.DepositValue is >= 1 and <= 100, "depositValue", "Use 1 to 100 percent.");
        v.Check(request.DepositKind != DepositKind.Fixed || request.DepositValue is >= 1 and <= Money.MaxMinor, "depositValue", "Enter a valid deposit.");
        v.Check(
            request.BookingMode != BookingMode.Instant || request.DepositKind == DepositKind.None,
            "bookingMode",
            "Instant booking is only available without a deposit (deposits are confirmed by you before the booking is final).");
        v.ThrowIfInvalid();

        ServiceOffering service;
        var now = clock.GetUtcNow();
        if (id is null)
        {
            if (await db.Services.CountAsync(s => s.ArtistId == artist.Id, cancellationToken) >= 30)
            {
                throw AppException.Validation("title", "You can have up to 30 services.");
            }

            service = new ServiceOffering { ArtistId = artist.Id, CreatedAt = now };
            db.Services.Add(service);
        }
        else
        {
            service = await db.Services.FirstOrDefaultAsync(s => s.Id == id && s.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Service");
        }

        service.Kind = request.Kind;
        service.Title = title!;
        service.Description = description;
        service.DurationMinutes = request.DurationMinutes;
        service.BufferBeforeMinutes = request.BufferBeforeMinutes;
        service.BufferAfterMinutes = request.BufferAfterMinutes;
        service.MinLeadMinutes = request.MinLeadMinutes;
        service.MaxHorizonDays = request.MaxHorizonDays;
        service.BookingMode = request.BookingMode;
        service.DepositKind = request.DepositKind;
        service.DepositValue = request.DepositKind == DepositKind.None ? 0 : request.DepositValue;
        service.PriceMinor = request.PriceMinor;
        service.Active = request.Active;
        service.SortOrder = request.SortOrder;
        service.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(service);
    }

    public async Task DeleteServiceAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var service = await db.Services.FirstOrDefaultAsync(s => s.Id == id && s.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Service");
        db.Services.Remove(service);
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---------------- Helpers ----------------

    private string? ValidateSlug(Validator v, string? raw)
    {
        var slug = raw?.Trim().ToLowerInvariant();
        v.Check(slug is not null && SlugPattern().IsMatch(slug), "slug", "Use 3–40 lowercase letters, numbers and dashes.");
        v.Check(slug is null || !ReservedSlugs.Contains(slug), "slug", "That link is reserved. Try another.");
        return slug;
    }

    public static ArtistProfileDto ToDto(Artist a) => new(
        a.Id, a.Slug, a.DisplayName, a.Bio, a.InstagramHandle, a.Country, a.Currency, a.TimeZone, a.Language, a.ThemeKey, a.CustomCssDraft, a.CustomCssPublished,
        a.CustomCssEntitled, a.PreferredRequestView, a.DeclineNotifyDelayMinutes, a.ApprovalHoldHours, a.SlotStepMinutes, a.AcceptingRequests);

    public static ServiceDto ToDto(ServiceOffering s) => new(
        s.Id, s.Kind, s.Title, s.Description, s.DurationMinutes, s.BufferBeforeMinutes, s.BufferAfterMinutes, s.MinLeadMinutes, s.MaxHorizonDays, s.BookingMode,
        s.DepositKind, s.DepositValue, s.PriceMinor, s.Active, s.SortOrder);

    [GeneratedRegex("^[a-z0-9](?:[a-z0-9-]{1,38})[a-z0-9]$")]
    private static partial Regex SlugPattern();

    [GeneratedRegex("^[A-Za-z0-9._]{1,60}$")]
    private static partial Regex InstagramPattern();
}
