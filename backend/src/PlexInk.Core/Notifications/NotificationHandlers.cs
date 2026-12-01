using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Persistence;
using PlexInk.Core.Requests;
using PlexInk.Core.Scheduling;

namespace PlexInk.Core.Notifications;

/// <summary>Builds every notification at send time from current data (client links are minted here, never stored in payloads).</summary>
public sealed class NotificationComposer(PlexInkDbContext db, EmailComposer composer, ClientLinks links, AppSettings app)
{
    public const string ReminderClient = "booking_reminder_client";

    private sealed record Recipient(string Email, Language Language, string Name, Guid? ContactId);

    /// <summary>Returns null when the subject no longer exists (nothing to send).</summary>
    public async Task<EmailMessage?> ComposeAsync(string kind, Guid id, Guid? secondaryId, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case EmailKinds.RequestReceivedClient:
            case EmailKinds.RequestNewArtist:
            case EmailKinds.RequestDeclinedClient:
            {
                var request = await db.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
                if (request is null)
                {
                    return null;
                }

                var artist = await ArtistAsync(request.ArtistId, cancellationToken);
                if (kind == EmailKinds.RequestNewArtist)
                {
                    var to = await ArtistRecipientAsync(artist, cancellationToken);
                    var l = to.Language;
                    return composer.Render(to.Email, l, new EmailContent(
                        T(l, $"New tattoo request from {request.ClientName}", $"Nueva solicitud de tatuaje de {request.ClientName}"),
                        T(l, "You have a new request", "Tienes una nueva solicitud"),
                        [$"{request.ClientName}: {Clip(request.Idea, 280)}", $"{request.Placement} · {request.Size} · {request.Style}"],
                        T(l, "Review request", "Ver solicitud"),
                        app.FrontendUrl($"/app/requests/{request.Id}")));
                }

                var client = await ContactAsync(request.ClientContactId, cancellationToken);
                var lang = client.Language;
                var portal = await PortalAsync(client, cancellationToken);
                return kind == EmailKinds.RequestReceivedClient
                    ? composer.Render(client.Email, lang, new EmailContent(
                        T(lang, $"{artist.DisplayName} received your tattoo request", $"{artist.DisplayName} recibió tu solicitud de tatuaje"),
                        T(lang, $"Thanks, {client.Name}!", $"¡Gracias, {client.Name}!"),
                        [
                            T(lang, $"Your request was sent to {artist.DisplayName}. You'll get an email when they reply.", $"Tu solicitud fue enviada a {artist.DisplayName}. Te avisaremos por correo cuando responda."),
                            T(lang, "Use the link below to check the status or send a message.", "Usa el enlace de abajo para ver el estado o enviar un mensaje."),
                        ],
                        T(lang, "View my request", "Ver mi solicitud"),
                        portal))
                    : composer.Render(client.Email, lang, new EmailContent(
                        T(lang, $"Update on your request to {artist.DisplayName}", $"Actualización de tu solicitud a {artist.DisplayName}"),
                        T(lang, "Thanks for reaching out", "Gracias por escribir"),
                        [
                            T(lang, $"{artist.DisplayName} can't take this project right now. Thank you for thinking of them.", $"{artist.DisplayName} no puede tomar este proyecto por ahora. Gracias por pensar en su trabajo."),
                        ],
                        T(lang, "View request", "Ver solicitud"),
                        portal));
            }

            case EmailKinds.MessageClient:
            case EmailKinds.MessageArtist:
            {
                var message = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
                var request = message is null ? null : await db.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == message.RequestId, cancellationToken);
                if (message is null || request is null)
                {
                    return null;
                }

                var artist = await ArtistAsync(request.ArtistId, cancellationToken);
                if (kind == EmailKinds.MessageArtist)
                {
                    var to = await ArtistRecipientAsync(artist, cancellationToken);
                    var l = to.Language;
                    return composer.Render(to.Email, l, new EmailContent(
                        T(l, $"New message from {request.ClientName}", $"Nuevo mensaje de {request.ClientName}"),
                        request.ClientName,
                        [Clip(message.Body, 2000)],
                        T(l, "Reply", "Responder"),
                        app.FrontendUrl($"/app/requests/{request.Id}")));
                }

                var client = await ContactAsync(request.ClientContactId, cancellationToken);
                var lang = client.Language;
                return composer.Render(client.Email, lang, new EmailContent(
                    T(lang, $"New message from {artist.DisplayName}", $"Nuevo mensaje de {artist.DisplayName}"),
                    artist.DisplayName,
                    [Clip(message.Body, 2000)],
                    T(lang, "Reply", "Responder"),
                    await PortalAsync(client, cancellationToken)));
            }

            case EmailKinds.QuoteSentClient:
            case EmailKinds.QuoteDecidedArtist:
            {
                var quote = await db.Quotes.AsNoTracking().FirstOrDefaultAsync(q => q.Id == id, cancellationToken);
                var project = quote is null ? null : await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == quote.ProjectId, cancellationToken);
                if (quote is null || project is null)
                {
                    return null;
                }

                var artist = await ArtistAsync(project.ArtistId, cancellationToken);
                var client = await ContactAsync(project.ClientContactId, cancellationToken);
                if (kind == EmailKinds.QuoteDecidedArtist)
                {
                    var to = await ArtistRecipientAsync(artist, cancellationToken);
                    var l = to.Language;
                    var accepted = quote.Status == QuoteStatus.Accepted;
                    return composer.Render(to.Email, l, new EmailContent(
                        accepted ? T(l, $"{client.Name} accepted your quote", $"{client.Name} aceptó tu cotización") : T(l, $"{client.Name} declined your quote", $"{client.Name} rechazó tu cotización"),
                        accepted ? T(l, "Quote accepted", "Cotización aceptada") : T(l, "Quote declined", "Cotización rechazada"),
                        [
                            $"#{quote.Number}: {Format(quote.TotalMinor, quote.Currency, l)}",
                            accepted && quote.DepositMinor > 0
                                ? T(l, $"Next: record the {Format(quote.DepositMinor, quote.Currency, l)} deposit when it arrives.", $"Siguiente: registra el depósito de {Format(quote.DepositMinor, quote.Currency, l)} cuando llegue.")
                                : T(l, "Open the project for next steps.", "Abre el proyecto para los siguientes pasos."),
                        ],
                        T(l, "Open project", "Abrir proyecto"),
                        app.FrontendUrl($"/app/projects/{project.Id}")));
                }

                var lang = client.Language;
                var lines = new List<string>
                {
                    T(lang, $"Total: {Format(quote.TotalMinor, quote.Currency, lang)}", $"Total: {Format(quote.TotalMinor, quote.Currency, lang)}"),
                };
                if (quote.DepositMinor > 0)
                {
                    lines.Add(T(lang, $"Deposit to book: {Format(quote.DepositMinor, quote.Currency, lang)}", $"Depósito para agendar: {Format(quote.DepositMinor, quote.Currency, lang)}"));
                }

                if (quote.EstimatedSessions is { } sessions)
                {
                    lines.Add(T(lang, $"Estimated sessions: {sessions}", $"Sesiones estimadas: {sessions}"));
                }

                if (!string.IsNullOrWhiteSpace(quote.Notes))
                {
                    lines.Add(Clip(quote.Notes, 1500));
                }

                return composer.Render(client.Email, lang, new EmailContent(
                    T(lang, $"Your quote from {artist.DisplayName}", $"Tu cotización de {artist.DisplayName}"),
                    T(lang, "Your quote is ready", "Tu cotización está lista"),
                    lines,
                    T(lang, "Review and accept", "Revisar y aceptar"),
                    await PortalAsync(client, cancellationToken)));
            }

            case EmailKinds.DepositConfirmedClient:
            case EmailKinds.SessionsScheduledClient:
            {
                var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
                if (project is null)
                {
                    return null;
                }

                var artist = await ArtistAsync(project.ArtistId, cancellationToken);
                var client = await ContactAsync(project.ClientContactId, cancellationToken);
                var lang = client.Language;
                if (kind == EmailKinds.DepositConfirmedClient)
                {
                    return composer.Render(client.Email, lang, new EmailContent(
                        T(lang, $"{artist.DisplayName} confirmed your deposit", $"{artist.DisplayName} confirmó tu depósito"),
                        T(lang, "Deposit received", "Depósito recibido"),
                        [T(lang, "Your artist will now pick dates with you.", "Tu artista ahora agendará las fechas contigo.")],
                        T(lang, "View project", "Ver proyecto"),
                        await PortalAsync(client, cancellationToken)));
                }

                var appointment = secondaryId is null ? null : await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == secondaryId, cancellationToken);
                if (appointment is null || appointment.Status != AppointmentStatus.Confirmed)
                {
                    return null;
                }

                var where = await LocationLineAsync(appointment.LocationId, cancellationToken);
                return composer.Render(client.Email, lang, new EmailContent(
                    T(lang, $"Session booked with {artist.DisplayName}", $"Sesión agendada con {artist.DisplayName}"),
                    T(lang, "Your session is booked", "Tu sesión está agendada"),
                    [When(appointment, lang), where],
                    T(lang, "View details", "Ver detalles"),
                    await PortalAsync(client, cancellationToken)));
            }

            case EmailKinds.BookingConfirmedClient:
            case EmailKinds.BookingPendingClient:
            case EmailKinds.BookingDeclinedClient:
            case EmailKinds.BookingCancelledClient:
            case EmailKinds.BookingExpiredClient:
            case EmailKinds.BookingRescheduledClient:
            case ReminderClient:
            case EmailKinds.BookingNewArtist:
            case EmailKinds.BookingCancelledArtist:
            {
                var appointment = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
                if (appointment is null)
                {
                    return null;
                }

                var artist = await ArtistAsync(appointment.ArtistId, cancellationToken);
                var service = appointment.ServiceOfferingId is null
                    ? null
                    : await db.Services.AsNoTracking().Where(s => s.Id == appointment.ServiceOfferingId).Select(s => s.Title).FirstOrDefaultAsync(cancellationToken);
                var where = await LocationLineAsync(appointment.LocationId, cancellationToken);
                if (kind is EmailKinds.BookingNewArtist or EmailKinds.BookingCancelledArtist)
                {
                    var to = await ArtistRecipientAsync(artist, cancellationToken);
                    var l = to.Language;
                    var who = appointment.ClientName ?? T(l, "A client", "Un cliente");
                    var isNew = kind == EmailKinds.BookingNewArtist;
                    var pending = appointment.Status == AppointmentStatus.Pending;
                    return composer.Render(to.Email, l, new EmailContent(
                        isNew
                            ? (pending ? T(l, $"Booking request from {who}", $"Solicitud de cita de {who}") : T(l, $"New booking: {who}", $"Nueva cita: {who}"))
                            : T(l, $"{who} cancelled", $"{who} canceló"),
                        isNew ? (pending ? T(l, "Approve or decline", "Aprueba o rechaza") : T(l, "New booking", "Nueva cita")) : T(l, "Booking cancelled — the slot is open again", "Cita cancelada — el horario quedó libre"),
                        [service ?? T(l, "Appointment", "Cita"), When(appointment, l), where, .. appointment.CancelReason is { } reason && !isNew ? [reason] : Array.Empty<string>()],
                        isNew ? T(l, "Open agenda", "Abrir agenda") : T(l, "Share the opening", "Compartir horario libre"),
                        app.FrontendUrl($"/app/agenda?date={DateOnly.FromDateTime(TimeZones.ToLocal(appointment.StartsAt, TimeZones.Get(appointment.TimeZone)).DateTime):yyyy-MM-dd}")));
                }

                if (appointment.ClientContactId is null)
                {
                    return null;
                }

                var client = await ContactAsync(appointment.ClientContactId.Value, cancellationToken);
                var lang = client.Language;
                var title = service ?? T(lang, "Appointment", "Cita");
                var (subject, heading, extra) = kind switch
                {
                    EmailKinds.BookingConfirmedClient => (
                        T(lang, $"Confirmed: {title} with {artist.DisplayName}", $"Confirmada: {title} con {artist.DisplayName}"),
                        T(lang, "You're booked", "Tu cita está confirmada"),
                        (string?)null),
                    EmailKinds.BookingPendingClient => (
                        T(lang, $"Requested: {title} with {artist.DisplayName}", $"Solicitada: {title} con {artist.DisplayName}"),
                        T(lang, "Waiting for your artist", "Esperando a tu artista"),
                        T(lang, "The time is held for you while the artist reviews it. You'll get an email when they confirm.", "El horario queda apartado mientras tu artista lo revisa. Te avisaremos cuando lo confirme.")),
                    EmailKinds.BookingDeclinedClient => (
                        T(lang, $"{artist.DisplayName} couldn't take this booking", $"{artist.DisplayName} no pudo tomar esta cita"),
                        T(lang, "Booking not confirmed", "Cita no confirmada"),
                        T(lang, "Feel free to pick another time.", "Puedes elegir otro horario.")),
                    EmailKinds.BookingExpiredClient => (
                        T(lang, $"Your booking request with {artist.DisplayName} expired", $"Tu solicitud de cita con {artist.DisplayName} venció"),
                        T(lang, "Request expired", "Solicitud vencida"),
                        T(lang, "The artist didn't confirm in time, so the time was released. You can pick another time.", "Tu artista no confirmó a tiempo y el horario se liberó. Puedes elegir otro.")),
                    EmailKinds.BookingCancelledClient => (
                        T(lang, $"Cancelled: {title} with {artist.DisplayName}", $"Cancelada: {title} con {artist.DisplayName}"),
                        T(lang, "Your booking was cancelled", "Tu cita fue cancelada"),
                        appointment.CancelReason),
                    EmailKinds.BookingRescheduledClient => (
                        T(lang, $"New time: {title} with {artist.DisplayName}", $"Nuevo horario: {title} con {artist.DisplayName}"),
                        T(lang, "Your booking moved", "Tu cita cambió de horario"),
                        null),
                    _ => (
                        T(lang, $"Reminder: {title} with {artist.DisplayName} tomorrow", $"Recordatorio: {title} con {artist.DisplayName} mañana"),
                        T(lang, "See you soon", "Nos vemos pronto"),
                        null),
                };
                var bookAgain = kind is EmailKinds.BookingDeclinedClient or EmailKinds.BookingExpiredClient;
                return composer.Render(client.Email, lang, new EmailContent(
                    subject,
                    heading,
                    [title, When(appointment, lang), where, .. extra is null ? Array.Empty<string>() : [extra]],
                    bookAgain ? T(lang, "Pick another time", "Elegir otro horario") : T(lang, "View or cancel", "Ver o cancelar"),
                    bookAgain ? app.FrontendUrl($"/{artist.Slug}/book") : await PortalAsync(client, cancellationToken)));
            }

            default:
                throw new InvalidOperationException($"Unknown email kind '{kind}'.");
        }
    }

    private static string T(Language lang, string en, string es) => EmailComposer.T(lang, en, es);

    private async Task<Artist> ArtistAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Artists.AsNoTracking().FirstAsync(a => a.Id == id, cancellationToken);

    private async Task<Recipient> ArtistRecipientAsync(Artist artist, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == artist.UserId, cancellationToken);
        return new Recipient(user.Email, artist.Language, artist.DisplayName, null);
    }

    private async Task<ClientContact> ContactAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ClientContacts.AsNoTracking().FirstAsync(c => c.Id == id, cancellationToken);

    /// <summary>Contact-wide link: only ever delivered by email (proof of inbox ownership).</summary>
    private async Task<string> PortalAsync(ClientContact contact, CancellationToken cancellationToken)
    {
        var token = links.Issue(contact.Id);
        await db.SaveChangesAsync(cancellationToken);
        return links.PortalUrl(token);
    }

    private async Task<string> LocationLineAsync(Guid locationId, CancellationToken cancellationToken)
    {
        var l = await db.Locations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == locationId, cancellationToken);
        return l is null ? string.Empty : string.Join(", ", new[] { l.Name, l.Address, l.City }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    public static string When(Appointment a, Language lang)
    {
        var tz = TimeZones.Get(a.TimeZone);
        var start = TimeZones.ToLocal(a.StartsAt, tz);
        var end = TimeZones.ToLocal(a.EndsAt, tz);
        var culture = Culture(lang);
        return $"{start.ToString("dddd d MMMM yyyy", culture)} · {start.ToString("t", culture)}–{end.ToString("t", culture)} ({a.TimeZone})";
    }

    public static string Format(long minor, string currency, Language lang) =>
        (minor / 100m).ToString("N2", Culture(lang)) + " " + currency;

    private static CultureInfo Culture(Language lang) => CultureInfo.GetCultureInfo(lang == Language.Es ? "es-MX" : "en-US");

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max] + "…";
}

public sealed class SendEmailJobHandler(NotificationComposer notifications, IEmailService email, ILogger<SendEmailJobHandler> logger) : IJobHandler
{
    public string JobType => JobTypes.SendEmail;

    public async Task<JobResult> HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JobQueue.Payload<EmailJob>(job);
        if (payload is null)
        {
            return JobResult.Fail("Missing payload");
        }

        var message = await notifications.ComposeAsync(payload.Kind, payload.Id, payload.SecondaryId, cancellationToken);
        if (message is null)
        {
            logger.LogInformation("Skipping {Kind} for {Id}: nothing to send", payload.Kind, payload.Id);
            return JobResult.Success;
        }

        try
        {
            await email.SendAsync(message, cancellationToken);
            return JobResult.Success;
        }
        catch (EmailDeliveryException ex)
        {
            return JobResult.RetryLater(ex.Message);
        }
    }
}

/// <summary>Sends a delayed decline notice unless the artist undid the decline in the meantime.</summary>
public sealed class DeclineNoticeJobHandler(PlexInkDbContext db, JobQueue jobs, TimeProvider clock) : IJobHandler
{
    public string JobType => JobTypes.DeclineNotice;

    public async Task<JobResult> HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JobQueue.Payload<DeclineNoticeJob>(job);
        if (payload is null)
        {
            return JobResult.Fail("Missing payload");
        }

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var marked = await db.RequestActions
            .Where(a => a.Id == payload.ActionId && a.UndoneAt == null && a.NotificationSentAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.NotificationSentAt, now), cancellationToken);

        // Touching the request bumps its row version, so a concurrent undo fails as stale instead of racing the email.
        var stillDeclined = await db.Requests
            .Where(r => r.Id == payload.RequestId && r.TriageStatus == TriageStatus.Declined)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UpdatedAt, now), cancellationToken);
        if (marked == 0 || stillDeclined == 0)
        {
            await tx.RollbackAsync(cancellationToken);
            return JobResult.Success;
        }

        jobs.Email(EmailKinds.RequestDeclinedClient, payload.RequestId);
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return JobResult.Success;
    }
}

public sealed class ReminderJobHandler(PlexInkDbContext db, NotificationComposer notifications, IEmailService email) : IJobHandler
{
    public string JobType => JobTypes.AppointmentReminder;

    public async Task<JobResult> HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JobQueue.Payload<ReminderJob>(job);
        if (payload is null)
        {
            return JobResult.Fail("Missing payload");
        }

        var appointment = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == payload.AppointmentId, cancellationToken);
        if (appointment is null || appointment.Status != AppointmentStatus.Confirmed || appointment.StartsAt != payload.ExpectedStart)
        {
            return JobResult.Success;
        }

        var message = await notifications.ComposeAsync(NotificationComposer.ReminderClient, appointment.Id, null, cancellationToken);
        if (message is null)
        {
            return JobResult.Success;
        }

        try
        {
            await email.SendAsync(message, cancellationToken);
            return JobResult.Success;
        }
        catch (EmailDeliveryException ex)
        {
            return JobResult.RetryLater(ex.Message);
        }
    }
}
