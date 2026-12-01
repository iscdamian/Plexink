using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Media;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Projects;
using PlexInk.Core.Scheduling;

namespace PlexInk.Core.Requests;

public sealed record PortalQuote(Guid Id, int Number, QuoteStatus Status, long TotalMinor, string Currency, long DepositMinor, int? EstimatedSessions, string? Notes, string? Terms, DateTimeOffset? ExpiresAt, DateTimeOffset? SentAt);

public sealed record PortalSession(int Number, int DurationMinutes, SessionStatus Status, DateTimeOffset? StartsAt, string? TimeZone);

public sealed record PortalRequest(
    Guid Id,
    string Idea,
    string Placement,
    PlacementMark? Mark,
    string Size,
    string Status,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> ImageUrls,
    IReadOnlyList<MessageDto> Messages,
    ProjectStatus? ProjectStatus,
    long DepositRequiredMinor,
    long DepositReceivedMinor,
    IReadOnlyList<PortalQuote> Quotes,
    IReadOnlyList<PortalSession> Sessions);

public sealed record PortalAppointment(
    Guid Id,
    AppointmentStatus Status,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string TimeZone,
    string LocationName,
    string? LocationAddress,
    string? LocationCity,
    string? ServiceTitle,
    DateTimeOffset? HoldExpiresAt,
    bool CanCancel);

public sealed record PortalView(
    string ArtistName,
    string ArtistSlug,
    string ClientName,
    Language Language,
    IReadOnlyList<PortalRequest> Requests,
    IReadOnlyList<PortalAppointment> Appointments);

/// <summary>
/// Client portal behind a secure link (no account). Contact-wide links see everything the client has with this artist;
/// scoped links see only their request or appointment.
/// </summary>
public sealed class ClientPortalService(
    PlexInkDbContext db,
    ClientLinks links,
    RequestService requests,
    ProjectService projects,
    BookingService booking,
    MediaService media,
    JobQueue jobs,
    TimeProvider clock)
{
    public static string ImageUrl(string token, Guid imageId) => $"/api/client/{token}/images/{imageId}";

    public async Task<PortalView> GetAsync(string token, CancellationToken cancellationToken)
    {
        var access = await RequireAsync(token, cancellationToken);
        var contact = await db.ClientContacts.AsNoTracking().FirstAsync(c => c.Id == access.ClientContactId, cancellationToken);
        var artist = await db.Artists.AsNoTracking().FirstAsync(a => a.Id == contact.ArtistId, cancellationToken);

        var requestRows = access.AppointmentId is not null
            ? []
            : await db.Requests.AsNoTracking()
                .Where(r => r.ClientContactId == contact.Id && (access.RequestId == null || r.Id == access.RequestId))
                .OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync(cancellationToken);
        var requestIds = requestRows.Select(r => r.Id).ToList();
        var projectRows = await db.Projects.AsNoTracking().Where(p => requestIds.Contains(p.RequestId)).ToListAsync(cancellationToken);
        var projectIds = projectRows.Select(p => p.Id).ToList();
        var facts = await projects.FactsAsync(projectIds, cancellationToken);
        var images = await db.RequestImages.AsNoTracking().Where(i => requestIds.Contains(i.RequestId)).OrderBy(i => i.SortOrder).ToListAsync(cancellationToken);
        var messages = await db.Messages.AsNoTracking().Where(m => requestIds.Contains(m.RequestId)).OrderBy(m => m.CreatedAt).ToListAsync(cancellationToken);
        var declineSent = await db.RequestActions.AsNoTracking()
            .Where(a => requestIds.Contains(a.RequestId) && a.Action == TriageAction.Decline && a.UndoneAt == null && a.NotificationSentAt != null)
            .Select(a => a.RequestId).ToListAsync(cancellationToken);

        var appointmentQuery = db.Appointments.AsNoTracking().Where(a => a.ClientContactId == contact.Id && a.Status != AppointmentStatus.Expired);
        appointmentQuery = access switch
        {
            { AppointmentId: { } appointmentId } => appointmentQuery.Where(a => a.Id == appointmentId),
            { RequestId: not null } => appointmentQuery.Where(a => a.ProjectId != null && projectIds.Contains(a.ProjectId.Value)),
            _ => appointmentQuery,
        };
        var now = clock.GetUtcNow();
        var appointments = await appointmentQuery
            .OrderByDescending(a => a.StartsAt).Take(100)
            .Select(a => new
            {
                A = a,
                Location = db.Locations.Where(l => l.Id == a.LocationId).Select(l => new { l.Name, l.Address, l.City }).First(),
                Service = db.Services.Where(s => s.Id == a.ServiceOfferingId).Select(s => s.Title).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var sessionStarts = appointments.Where(a => a.A.SessionId != null).ToDictionary(a => a.A.Id, a => a.A);

        var portalRequests = requestRows.Select(r =>
        {
            var project = projectRows.FirstOrDefault(p => p.RequestId == r.Id);
            ProjectStatus? status = null;
            long required = 0, received = 0;
            IReadOnlyList<PortalQuote> quotes = [];
            IReadOnlyList<PortalSession> sessions = [];
            if (project is not null)
            {
                var f = facts[project.Id];
                (var derived, required, received) = ProjectService.Derive(project, f);
                status = derived;
                quotes = f.Quotes.Where(q => q.Status != QuoteStatus.Draft).OrderByDescending(q => q.Number)
                    .Select(q => new PortalQuote(q.Id, q.Number, q.Status, q.TotalMinor, q.Currency, q.DepositMinor, q.EstimatedSessions, q.Notes, q.Terms, q.ExpiresAt, q.SentAt))
                    .ToList();
                sessions = f.Sessions.Where(s => s.Status != SessionStatus.Cancelled).OrderBy(s => s.Number)
                    .Select(s =>
                    {
                        var appointment = s.AppointmentId is { } id && sessionStarts.TryGetValue(id, out var a) ? a : null;
                        return new PortalSession(s.Number, s.DurationMinutes, s.Status, appointment?.StartsAt, appointment?.TimeZone);
                    })
                    .ToList();
            }

            // A decline stays invisible until its delayed notice went out (the artist may still undo it).
            var clientStatus = r.TriageStatus == TriageStatus.Declined && declineSent.Contains(r.Id) ? "Declined" : status?.ToString() ?? "Received";
            return new PortalRequest(
                r.Id, r.Idea, r.Placement, PlacementMark.From(r), r.Size, clientStatus, r.CreatedAt,
                images.Where(i => i.RequestId == r.Id).Select(i => ImageUrl(token, i.Id)).ToList(),
                messages.Where(m => m.RequestId == r.Id).Select(m => new MessageDto(m.Id, m.Sender, m.Body, m.CreatedAt)).ToList(),
                status, required, received, quotes, sessions);
        }).ToList();

        var portalAppointments = appointments.Select(a => new PortalAppointment(
            a.A.Id, a.A.Status, a.A.StartsAt, a.A.EndsAt, a.A.TimeZone, a.Location.Name, a.Location.Address, a.Location.City, a.Service, a.A.HoldExpiresAt,
            a.A.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed && a.A.StartsAt > now)).ToList();

        return new PortalView(artist.DisplayName, artist.Slug, contact.Name, contact.Language, portalRequests, portalAppointments);
    }

    public async Task<MessageDto> MessageAsync(string token, Guid requestId, string? body, CancellationToken cancellationToken)
    {
        var access = await RequireAsync(token, cancellationToken);
        var request = await RequestInScopeAsync(access, requestId, cancellationToken);
        var message = requests.AddMessage(request, MessageSender.Client, body);
        jobs.Email(EmailKinds.MessageArtist, message.Id);
        await db.SaveChangesAsync(cancellationToken);
        return new MessageDto(message.Id, message.Sender, message.Body, message.CreatedAt);
    }

    public async Task<QuoteDto> DecideQuoteAsync(string token, Guid quoteId, bool accept, CancellationToken cancellationToken)
    {
        var access = await RequireAsync(token, cancellationToken);
        var requestId = await db.Quotes.Where(q => q.Id == quoteId)
            .Join(db.Projects, q => q.ProjectId, p => p.Id, (q, p) => (Guid?)p.RequestId)
            .FirstOrDefaultAsync(cancellationToken) ?? throw AppException.NotFound("Quote");
        await RequestInScopeAsync(access, requestId, cancellationToken);
        return await projects.DecideAsync(access.ClientContactId, quoteId, accept, cancellationToken);
    }

    public async Task CancelAppointmentAsync(string token, Guid appointmentId, string? reason, CancellationToken cancellationToken)
    {
        var access = await RequireAsync(token, cancellationToken);
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == appointmentId && a.ClientContactId == access.ClientContactId, cancellationToken)
            ?? throw AppException.NotFound("Appointment");
        var inScope = access switch
        {
            { AppointmentId: { } id } => id == appointment.Id,
            { RequestId: { } requestId } => appointment.ProjectId is { } projectId && await db.Projects.AnyAsync(p => p.Id == projectId && p.RequestId == requestId, cancellationToken),
            _ => true,
        };
        if (!inScope)
        {
            throw AppException.NotFound("Appointment");
        }

        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed) || appointment.StartsAt <= clock.GetUtcNow())
        {
            throw AppException.InvalidTransition("This booking can't be cancelled anymore.");
        }

        await booking.CancelCoreAsync(appointment, ActorKind.Client, reason, cancellationToken);
        jobs.Email(EmailKinds.BookingCancelledArtist, appointment.Id);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Stale();
        }
    }

    public async Task<MediaFile> GetImageAsync(string token, Guid imageId, CancellationToken cancellationToken)
    {
        var access = await RequireAsync(token, cancellationToken);
        return await media.GetReferenceImageAsync(imageId, null, access, cancellationToken);
    }

    private async Task<ClientAccessToken> RequireAsync(string token, CancellationToken cancellationToken) =>
        await links.ResolveAsync(token, cancellationToken)
            ?? throw new AppException(ErrorCodes.InvalidOrExpiredToken, 404, "Link expired", "This link is invalid or expired. Use the latest email from your artist.");

    private async Task<TattooRequest> RequestInScopeAsync(ClientAccessToken access, Guid requestId, CancellationToken cancellationToken)
    {
        if (access.AppointmentId is not null || (access.RequestId is { } scoped && scoped != requestId))
        {
            throw AppException.NotFound("Request");
        }

        return await db.Requests.FirstOrDefaultAsync(r => r.Id == requestId && r.ClientContactId == access.ClientContactId, cancellationToken)
            ?? throw AppException.NotFound("Request");
    }
}
