using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;
using PlexInk.Core.Security;

namespace PlexInk.Core.Requests;

/// <summary>Client contacts and their secure, expiring portal links.</summary>
public sealed class ClientLinks(PlexInkDbContext db, TokenProtector protector, AuthSettings settings, AppSettings app, TimeProvider clock)
{
    /// <summary>Finds or creates the artist's contact by email. Public submissions never overwrite an existing contact's details.</summary>
    public async Task<ClientContact> UpsertContactAsync(Guid artistId, string name, string email, string? phone, Language language, CancellationToken cancellationToken)
    {
        var normalized = EmailAddress.Normalize(email);
        var existing = await db.ClientContacts.FirstOrDefaultAsync(c => c.ArtistId == artistId && c.Email == normalized, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var now = clock.GetUtcNow();
        var contact = new ClientContact { ArtistId = artistId, Name = name, Email = normalized, Phone = phone, Language = language, CreatedAt = now, UpdatedAt = now };
        db.ClientContacts.Add(contact);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return contact;
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.Entry(contact).State = EntityState.Detached;
            return await db.ClientContacts.FirstAsync(c => c.ArtistId == artistId && c.Email == normalized, cancellationToken);
        }
    }

    /// <summary>
    /// Issues a portal token (caller saves). Pass a request or appointment to scope it; contact-wide tokens
    /// (both null) must only ever be delivered by email.
    /// </summary>
    public string Issue(Guid contactId, Guid? requestId = null, Guid? appointmentId = null)
    {
        var token = TokenProtector.CreateToken();
        var now = clock.GetUtcNow();
        db.ClientAccessTokens.Add(new ClientAccessToken
        {
            ClientContactId = contactId,
            TokenHash = protector.Hash(HashPurposes.ClientLink, token),
            RequestId = requestId,
            AppointmentId = appointmentId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(settings.ClientLinkDays),
        });
        return token;
    }

    public string PortalUrl(string token) => app.FrontendUrl("/c/" + token);

    public async Task<ClientAccessToken?> ResolveAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
        {
            return null;
        }

        var hash = protector.Hash(HashPurposes.ClientLink, token.Trim());
        var now = clock.GetUtcNow();
        return await db.ClientAccessTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash && t.ExpiresAt > now, cancellationToken);
    }
}
