using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;

namespace PlexInk.Core.Artists;

public static class ArtistAccess
{
    /// <summary>The signed-in user's artist profile. Every artist-side query is then scoped by its id (tenant isolation).</summary>
    public static async Task<Artist> RequireArtistAsync(this PlexInkDbContext db, Guid userId, CancellationToken cancellationToken, bool tracking = false)
    {
        var query = tracking ? db.Artists : db.Artists.AsNoTracking();
        return await query.FirstOrDefaultAsync(a => a.UserId == userId, cancellationToken)
            ?? throw new AppException(ErrorCodes.ProfileRequired, 403, "Create your artist profile first");
    }

    public static async Task<Artist> PublicArtistAsync(this PlexInkDbContext db, string slug, CancellationToken cancellationToken)
    {
        var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();
        return await db.Artists.AsNoTracking().FirstOrDefaultAsync(a => a.Slug == normalized, cancellationToken)
            ?? throw AppException.NotFound("Artist");
    }
}
