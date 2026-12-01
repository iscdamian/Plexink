using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;
using PlexInk.Core.Security;

namespace PlexInk.Core.Scheduling;

public sealed record AddFeedRequest(string? Name, string? Url);

public sealed record IcalFeedDto(Guid Id, string Name, bool HasUrl, string? UrlHint, int LastEventCount, DateTimeOffset? LastImportedAt, string? LastError);

public sealed record ImportResult(IcalFeedDto Feed, int Imported, IReadOnlyList<Guid> ConflictingAppointmentIds);

public sealed record ParsedBusy(string? Uid, string? Title, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool AllDay);

/// <summary>
/// Google Calendar (or any calendar) import via iCal — a file export or the calendar's secret iCal address. Busy events
/// become blocks; URL feeds refresh periodically. No Google API app or OAuth needed.
/// </summary>
public sealed class IcalService(
    PlexInkDbContext db,
    TokenProtector protector,
    SafeFeedFetcher fetcher,
    IcalSettings settings,
    TimeProvider clock,
    ILogger<IcalService> logger)
{
    public const int MaxOccurrences = 2000;
    public const int MaxFeedsPerArtist = 10;

    public async Task<List<IcalFeedDto>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var feeds = await db.IcalFeeds.AsNoTracking().Where(f => f.ArtistId == artist.Id).OrderBy(f => f.CreatedAt).ToListAsync(cancellationToken);
        return feeds.Select(ToDto).ToList();
    }

    public async Task<ImportResult> AddUrlFeedAsync(Guid userId, AddFeedRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var uri = SafeFeedFetcher.Normalize(request.Url, settings.AllowPrivateNetworks)
            ?? throw AppException.Validation("url", "Paste the calendar's https:// or webcal:// iCal address.");
        await EnsureFeedLimitAsync(artist.Id, cancellationToken);
        var content = await fetcher.FetchAsync(uri, cancellationToken);
        var feed = new IcalFeed
        {
            ArtistId = artist.Id,
            Name = CleanName(request.Name, uri.Host),
            UrlEncrypted = protector.EncryptString(uri.ToString()),
            UrlHint = uri.Host,
            CreatedAt = clock.GetUtcNow(),
        };
        return await ImportAsync(artist, feed, content, isNew: true, cancellationToken);
    }

    public async Task<ImportResult> ImportFileAsync(Guid userId, string? name, Stream file, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        await EnsureFeedLimitAsync(artist.Id, cancellationToken);
        using var reader = new StreamReader(file);
        var buffer = new char[settings.MaxBytes + 1];
        var length = await reader.ReadBlockAsync(buffer, cancellationToken);
        if (length > settings.MaxBytes)
        {
            throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "That file is too large.");
        }

        var feed = new IcalFeed { ArtistId = artist.Id, Name = CleanName(name, "Imported calendar"), CreatedAt = clock.GetUtcNow() };
        return await ImportAsync(artist, feed, new string(buffer, 0, length), isNew: true, cancellationToken);
    }

    public async Task<ImportResult> RefreshAsync(Guid userId, Guid feedId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var feed = await db.IcalFeeds.FirstOrDefaultAsync(f => f.Id == feedId && f.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Calendar");
        if (feed.UrlEncrypted is null)
        {
            throw AppException.InvalidTransition("File imports can't refresh. Import the file again or use the calendar's iCal address.");
        }

        return await RefreshCoreAsync(artist, feed, cancellationToken);
    }

    public async Task DeleteAsync(Guid userId, Guid feedId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var deleted = await db.IcalFeeds.Where(f => f.Id == feedId && f.ArtistId == artist.Id).ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            throw AppException.NotFound("Calendar");
        }
    }

    /// <summary>Worker: refreshes URL feeds older than the refresh interval. Returns the number refreshed.</summary>
    public async Task<int> RefreshDueAsync(CancellationToken cancellationToken)
    {
        var due = clock.GetUtcNow().AddHours(-settings.RefreshHours);
        var feeds = await db.IcalFeeds.Where(f => f.UrlEncrypted != null && (f.LastImportedAt == null || f.LastImportedAt < due))
            .OrderBy(f => f.LastImportedAt).Take(20).ToListAsync(cancellationToken);
        var count = 0;
        foreach (var feed in feeds)
        {
            var artist = await db.Artists.AsNoTracking().FirstAsync(a => a.Id == feed.ArtistId, cancellationToken);
            try
            {
                await RefreshCoreAsync(artist, feed, cancellationToken);
                count++;
            }
            catch (AppException ex)
            {
                logger.LogInformation("iCal refresh failed for feed {FeedId}: {Detail}", feed.Id, ex.Detail);
            }
        }

        return count;
    }

    private async Task<ImportResult> RefreshCoreAsync(Artist artist, IcalFeed feed, CancellationToken cancellationToken)
    {
        try
        {
            var uri = SafeFeedFetcher.Normalize(protector.DecryptString(feed.UrlEncrypted!), settings.AllowPrivateNetworks)
                ?? throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "The saved address is no longer valid.");
            var content = await fetcher.FetchAsync(uri, cancellationToken);
            return await ImportAsync(artist, feed, content, isNew: false, cancellationToken);
        }
        catch (AppException ex) when (ex.Code == ErrorCodes.ImportFailed)
        {
            // Keep the previous blocks; record the error for the artist.
            feed.LastError = ex.Detail;
            feed.LastImportedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            throw;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            feed.LastError = "Add this calendar again (the stored address can't be read).";
            await db.SaveChangesAsync(cancellationToken);
            throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", feed.LastError);
        }
    }

    private async Task<ImportResult> ImportAsync(Artist artist, IcalFeed feed, string content, bool isNew, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var busy = Parse(content, TimeZones.Get(artist.TimeZone), now);

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        if (isNew)
        {
            db.IcalFeeds.Add(feed);
        }
        else
        {
            await db.TimeBlocks.Where(b => b.IcalFeedId == feed.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var item in busy)
        {
            db.TimeBlocks.Add(new TimeBlock
            {
                ArtistId = artist.Id,
                StartsAt = item.StartsAt,
                EndsAt = item.EndsAt,
                AllDay = item.AllDay,
                Title = item.Title is { Length: > 200 } t ? t[..200] : item.Title,
                Source = BlockSource.Ical,
                IcalFeedId = feed.Id,
                ExternalUid = item.Uid is { Length: > 500 } u ? u[..500] : item.Uid,
                CreatedAt = now,
            });
        }

        feed.LastEventCount = busy.Count;
        feed.LastImportedAt = now;
        feed.LastError = null;
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        var conflicts = new HashSet<Guid>();
        if (busy.Count > 0)
        {
            var from = busy.Min(b => b.StartsAt);
            var until = busy.Max(b => b.EndsAt);
            var candidates = await db.Appointments.AsNoTracking()
                .Where(a => a.ArtistId == artist.Id && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed)
                    && a.OccupiedFrom < until && a.OccupiedUntil > from)
                .Select(a => new { a.Id, a.OccupiedFrom, a.OccupiedUntil })
                .ToListAsync(cancellationToken);
            foreach (var a in candidates.Where(a => busy.Any(b => b.StartsAt < a.OccupiedUntil && a.OccupiedFrom < b.EndsAt)))
            {
                conflicts.Add(a.Id);
            }
        }

        logger.LogInformation("Imported {Count} busy periods into feed {FeedId}", busy.Count, feed.Id);
        return new ImportResult(ToDto(feed), busy.Count, conflicts.ToList());
    }

    /// <summary>Parses busy periods from iCalendar text: skips free (TRANSPARENT) and cancelled events, expands recurrences for a year.</summary>
    public static List<ParsedBusy> Parse(string content, TimeZoneInfo defaultZone, DateTimeOffset now)
    {
        Calendar? cal;
        try
        {
            cal = Calendar.Load(content);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "That doesn't look like an iCalendar (.ics) file.");
        }

        if (cal is null)
        {
            throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "That doesn't look like an iCalendar (.ics) file.");
        }

        var windowStart = now.AddDays(-1);
        var windowEnd = now.AddDays(365);
        var result = new List<ParsedBusy>();
        IEnumerable<Occurrence> occurrences;
        try
        {
            occurrences = cal.GetOccurrences(new CalDateTime(windowStart.UtcDateTime), new EvaluationOptions { MaxUnmatchedIncrementsLimit = 5000 })
                .TakeWhileBefore(new CalDateTime(windowEnd.UtcDateTime));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "We couldn't read the events in that calendar.");
        }

        using var enumerator = occurrences.GetEnumerator();
        while (result.Count < MaxOccurrences)
        {
            try
            {
                if (!enumerator.MoveNext())
                {
                    break;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new AppException(ErrorCodes.ImportFailed, 422, "Calendar import failed", "We couldn't read the events in that calendar.");
            }

            var occurrence = enumerator.Current;
            if (occurrence.Source is not CalendarEvent ev
                || string.Equals(ev.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ev.Transparency, "TRANSPARENT", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var startCal = occurrence.Period.StartTime;
                var allDay = !startCal.HasTime;
                var start = ToInstant(startCal, defaultZone);
                var endCal = occurrence.Period.EffectiveEndTime;
                var end = endCal is null ? (allDay ? ToInstant(startCal.AddDays(1), defaultZone) : start) : ToInstant(endCal, defaultZone);
                if (end <= start || end <= windowStart || start >= windowEnd)
                {
                    continue;
                }

                result.Add(new ParsedBusy(ev.Uid, ev.Summary, start, end, allDay));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Skip events with unknown time zones or malformed times.
            }
        }

        return result;
    }

    private static DateTimeOffset ToInstant(CalDateTime value, TimeZoneInfo defaultZone)
    {
        if (!value.HasTime || value.IsFloating)
        {
            var local = value.Value;
            return TimeZones.ToInstant(DateOnly.FromDateTime(local), value.HasTime ? TimeOnly.FromDateTime(local) : TimeOnly.MinValue, defaultZone);
        }

        return new DateTimeOffset(DateTime.SpecifyKind(value.AsUtc, DateTimeKind.Utc));
    }

    private async Task EnsureFeedLimitAsync(Guid artistId, CancellationToken cancellationToken)
    {
        if (await db.IcalFeeds.CountAsync(f => f.ArtistId == artistId, cancellationToken) >= MaxFeedsPerArtist)
        {
            throw AppException.Validation("url", $"You can connect up to {MaxFeedsPerArtist} calendars.");
        }
    }

    private static string CleanName(string? name, string fallback)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();
        return trimmed.Length > 80 ? trimmed[..80] : trimmed;
    }

    private static IcalFeedDto ToDto(IcalFeed f) => new(f.Id, f.Name, f.UrlEncrypted is not null, f.UrlHint, f.LastEventCount, f.LastImportedAt, f.LastError);
}
