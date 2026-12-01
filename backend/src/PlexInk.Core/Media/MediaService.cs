using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;

namespace PlexInk.Core.Media;

public sealed record PortfolioItemDto(Guid Id, string Url, string? Caption, int SortOrder);

public sealed record PortfolioUpdate(string? Caption, int SortOrder);

public sealed record MediaFile(byte[] Content, string ContentType);

/// <summary>Portfolio images (public bucket) and client reference images (private bucket; owner or scoped client link only).</summary>
public sealed class MediaService(PlexInkDbContext db, IObjectStorage storage, StorageSettings settings, TimeProvider clock)
{
    public const int MaxPortfolioItems = 60;
    public const int MaxReferenceImages = 5;

    public static string PortfolioUrl(Guid id) => $"/api/public/portfolio/{id}";

    public static string RequestImageUrl(Guid id) => $"/api/media/requests/{id}";

    public async Task<List<PortfolioItemDto>> ListPortfolioAsync(Guid artistId, CancellationToken cancellationToken) =>
        await db.PortfolioItems.AsNoTracking().Where(p => p.ArtistId == artistId).OrderBy(p => p.SortOrder).ThenBy(p => p.CreatedAt)
            .Select(p => new PortfolioItemDto(p.Id, PortfolioUrl(p.Id), p.Caption, p.SortOrder)).ToListAsync(cancellationToken);

    public async Task<PortfolioItemDto> UploadPortfolioAsync(Guid userId, byte[] data, string? caption, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        if (caption is { Length: > 280 })
        {
            throw AppException.Validation("caption", "Use at most 280 characters.");
        }

        var count = await db.PortfolioItems.CountAsync(p => p.ArtistId == artist.Id, cancellationToken);
        if (count >= MaxPortfolioItems)
        {
            throw AppException.Validation("file", $"Your portfolio can have up to {MaxPortfolioItems} images.");
        }

        var image = ImageSanitizer.Clean(data, settings.MaxUploadBytes);
        var item = new PortfolioItem
        {
            ArtistId = artist.Id,
            ContentType = image.ContentType,
            SizeBytes = image.Content.Length,
            Caption = string.IsNullOrWhiteSpace(caption) ? null : caption.Trim(),
            SortOrder = count,
            CreatedAt = clock.GetUtcNow(),
        };
        item.StorageKey = $"{artist.Id:N}/{item.Id:N}.{image.Extension}";
        await storage.PutAsync(settings.PortfolioBucket, item.StorageKey, image.Content, image.ContentType, cancellationToken);
        db.PortfolioItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return new PortfolioItemDto(item.Id, PortfolioUrl(item.Id), item.Caption, item.SortOrder);
    }

    public async Task UpdatePortfolioAsync(Guid userId, Guid id, PortfolioUpdate update, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var item = await db.PortfolioItems.FirstOrDefaultAsync(p => p.Id == id && p.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Image");
        if (update.Caption is { Length: > 280 })
        {
            throw AppException.Validation("caption", "Use at most 280 characters.");
        }

        item.Caption = string.IsNullOrWhiteSpace(update.Caption) ? null : update.Caption.Trim();
        item.SortOrder = update.SortOrder;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeletePortfolioAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var item = await db.PortfolioItems.FirstOrDefaultAsync(p => p.Id == id && p.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Image");
        db.PortfolioItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync(settings.PortfolioBucket, item.StorageKey, cancellationToken);
    }

    /// <summary>Public: looks up only the portfolio table, so private reference images can never be served here.</summary>
    public async Task<MediaFile> GetPortfolioImageAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await db.PortfolioItems.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken) ?? throw AppException.NotFound("Image");
        var bytes = await storage.ReadAsync(settings.PortfolioBucket, item.StorageKey, cancellationToken) ?? throw AppException.NotFound("Image");
        return new MediaFile(bytes, item.ContentType);
    }

    /// <summary>Stores a reference image for a request (caller adds the entity and saves).</summary>
    public async Task<RequestImage> StoreReferenceAsync(Guid artistId, Guid requestId, byte[] data, int sortOrder, CancellationToken cancellationToken)
    {
        var image = ImageSanitizer.Clean(data, settings.MaxUploadBytes);
        var entity = new RequestImage { RequestId = requestId, ContentType = image.ContentType, SizeBytes = image.Content.Length, SortOrder = sortOrder, CreatedAt = clock.GetUtcNow() };
        entity.StorageKey = $"{artistId:N}/{requestId:N}/{entity.Id:N}.{image.Extension}";
        await storage.PutAsync(settings.PrivateBucket, entity.StorageKey, image.Content, image.ContentType, cancellationToken);
        return entity;
    }

    /// <summary>Reference image for the owning artist, or for a client link scoped to that request or contact.</summary>
    public async Task<MediaFile> GetReferenceImageAsync(Guid imageId, Guid? artistId, ClientAccessToken? clientToken, CancellationToken cancellationToken)
    {
        var row = await db.RequestImages.AsNoTracking().Where(i => i.Id == imageId)
            .Join(db.Requests, i => i.RequestId, r => r.Id, (i, r) => new { Image = i, r.ArtistId, r.ClientContactId, RequestId = r.Id })
            .FirstOrDefaultAsync(cancellationToken) ?? throw AppException.NotFound("Image");
        var allowed = (artistId is not null && row.ArtistId == artistId)
            || (clientToken is not null && clientToken.ClientContactId == row.ClientContactId
                && (clientToken.RequestId == row.RequestId || (clientToken.RequestId is null && clientToken.AppointmentId is null)));
        if (!allowed)
        {
            throw AppException.NotFound("Image");
        }

        var bytes = await storage.ReadAsync(settings.PrivateBucket, row.Image.StorageKey, cancellationToken) ?? throw AppException.NotFound("Image");
        return new MediaFile(bytes, row.Image.ContentType);
    }
}
