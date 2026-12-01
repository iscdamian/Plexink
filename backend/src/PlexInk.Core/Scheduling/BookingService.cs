using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Requests;
using PlexInk.Core.Security;

namespace PlexInk.Core.Scheduling;

public sealed record PublicBookingRequest(
    Guid ServiceId,
    Guid LocationId,
    DateTimeOffset StartsAt,
    string? Name,
    string? Email,
    string? Phone,
    string? Notes,
    Language? Language,
    bool Consent,
    string? IdempotencyKey);

public sealed record PublicBookingResult(Guid AppointmentId, AppointmentStatus Status, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string TimeZone, string PortalToken);

public sealed record ArtistBookingRequest(
    Guid LocationId,
    DateTimeOffset StartsAt,
    int DurationMinutes,
    Guid? ServiceId,
    string? ClientName,
    string? ClientEmail,
    string? Notes,
    bool NotifyClient);

public sealed record RescheduleRequest(DateTimeOffset StartsAt, int? DurationMinutes, Guid? LocationId, bool NotifyClient = true);

public sealed record CancelRequest(string? Reason, bool NotifyClient = true);

public sealed record AppointmentDto(
    Guid Id,
    AppointmentStatus Status,
    AppointmentSource Source,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset OccupiedFrom,
    DateTimeOffset OccupiedUntil,
    string TimeZone,
    Guid LocationId,
    Guid? ServiceId,
    string? ServiceTitle,
    Guid? ProjectId,
    Guid? SessionId,
    Guid? ClientContactId,
    string? ClientName,
    string? ClientEmail,
    string? Notes,
    DateTimeOffset? HoldExpiresAt,
    string? CancelReason);

public sealed class BookingService(
    PlexInkDbContext db,
    AvailabilityService availability,
    ClientLinks clients,
    JobQueue jobs,
    TimeProvider clock,
    ILogger<BookingService> logger)
{
    public const int MaxDurationMinutes = 14 * 60;

    public AvailabilityService Availability => availability;

    // ---------------- Public booking ----------------

    public async Task<PublicBookingResult> BookPublicAsync(string slug, PublicBookingRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.PublicArtistAsync(slug, cancellationToken);
        var v = new Validator();
        var name = v.Text(request.Name, "name", 120, required: true);
        v.Check(EmailAddress.IsValid(request.Email), "email", "Enter a valid email address.");
        var phone = v.Text(request.Phone, "phone", 40);
        var notes = v.Text(request.Notes, "notes", 2000);
        v.Check(request.Consent, "consent", "Please accept to continue.");
        var key = v.Text(request.IdempotencyKey, "idempotencyKey", 100, required: true);
        v.ThrowIfInvalid();

        var service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.ServiceId && s.ArtistId == artist.Id && s.Active, cancellationToken)
            ?? throw AppException.NotFound("Service");
        if (service.BookingMode == BookingMode.RequestOnly)
        {
            throw AppException.InvalidTransition("This service is booked through a tattoo request.");
        }

        var email = EmailAddress.Normalize(request.Email!);

        // Idempotent replay: same browser retrying the same submission.
        var replay = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.ArtistId == artist.Id && a.IdempotencyKey == key, cancellationToken);
        if (replay is not null)
        {
            return await ReplayAsync(replay, email, cancellationToken);
        }

        var location = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == request.LocationId && l.ArtistId == artist.Id && l.IsActive, cancellationToken)
            ?? throw AppException.NotFound("Location");
        var tz = TimeZones.Get(location.TimeZone);
        var startsAt = request.StartsAt.ToUniversalTime();
        var date = TimeZones.LocalDate(startsAt, tz);
        var slots = await availability.GetSlotsAsync(artist, service, location.Id, date, date, cancellationToken);
        if (!slots.Any(s => s.StartsAt == startsAt))
        {
            throw AppException.SlotUnavailable();
        }

        var contact = await clients.UpsertContactAsync(artist.Id, name!, email, phone, request.Language ?? artist.Language, cancellationToken);
        var now = clock.GetUtcNow();
        var instant = service.BookingMode == BookingMode.Instant;
        var appointment = new Appointment
        {
            ArtistId = artist.Id,
            LocationId = location.Id,
            ServiceOfferingId = service.Id,
            ClientContactId = contact.Id,
            ClientName = contact.Name,
            Status = instant ? AppointmentStatus.Confirmed : AppointmentStatus.Pending,
            Source = AppointmentSource.PublicBooking,
            StartsAt = startsAt,
            EndsAt = startsAt.AddMinutes(service.DurationMinutes),
            OccupiedFrom = startsAt.AddMinutes(-service.BufferBeforeMinutes),
            OccupiedUntil = startsAt.AddMinutes(service.DurationMinutes + service.BufferAfterMinutes),
            TimeZone = location.TimeZone,
            HoldExpiresAt = instant ? null : Min(now.AddHours(artist.ApprovalHoldHours), startsAt),
            Notes = notes,
            IdempotencyKey = key,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Appointments.Add(appointment);
        AddEvent(appointment.Id, instant ? "booked" : "requested", ActorKind.Client, null, startsAt);
        var token = clients.Issue(contact.Id, appointmentId: appointment.Id);
        if (instant)
        {
            jobs.Email(EmailKinds.BookingConfirmedClient, appointment.Id);
            ScheduleReminder(appointment, now);
        }
        else
        {
            jobs.Email(EmailKinds.BookingPendingClient, appointment.Id);
        }

        jobs.Email(EmailKinds.BookingNewArtist, appointment.Id);

        try
        {
            await SaveAppointmentAsync(artist.Id, cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            var existing = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.ArtistId == artist.Id && a.IdempotencyKey == key, cancellationToken)
                ?? throw AppException.Conflict("Please try again.");
            return await ReplayAsync(existing, email, cancellationToken);
        }

        logger.LogInformation("Public booking {AppointmentId} ({Status}) for artist {ArtistId}", appointment.Id, appointment.Status, artist.Id);
        return new PublicBookingResult(appointment.Id, appointment.Status, appointment.StartsAt, appointment.EndsAt, appointment.TimeZone, token);
    }

    private async Task<PublicBookingResult> ReplayAsync(Appointment existing, string email, CancellationToken cancellationToken)
    {
        var contact = await db.ClientContacts.AsNoTracking().FirstOrDefaultAsync(c => c.Id == existing.ClientContactId, cancellationToken);
        if (contact is null || contact.Email != email)
        {
            throw AppException.Conflict("This submission was already used. Reload the page and try again.");
        }

        var token = clients.Issue(contact.Id, appointmentId: existing.Id);
        await db.SaveChangesAsync(cancellationToken);
        return new PublicBookingResult(existing.Id, existing.Status, existing.StartsAt, existing.EndsAt, existing.TimeZone, token);
    }

    // ---------------- Artist calendar actions ----------------

    public async Task<AppointmentDto> CreateByArtistAsync(Guid userId, ArtistBookingRequest request, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var v = new Validator();
        v.Check(request.DurationMinutes is >= 15 and <= MaxDurationMinutes, "durationMinutes", "Use 15 minutes to 14 hours.");
        var clientName = v.Text(request.ClientName, "clientName", 120);
        var notes = v.Text(request.Notes, "notes", 2000);
        v.Check(request.ClientEmail is null or "" || EmailAddress.IsValid(request.ClientEmail), "clientEmail", "Enter a valid email address.");
        v.ThrowIfInvalid();

        var location = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == request.LocationId && l.ArtistId == artist.Id, cancellationToken)
            ?? throw AppException.NotFound("Location");
        ServiceOffering? service = null;
        if (request.ServiceId is { } serviceId)
        {
            service = await db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId && s.ArtistId == artist.Id, cancellationToken)
                ?? throw AppException.NotFound("Service");
        }

        ClientContact? contact = null;
        if (!string.IsNullOrWhiteSpace(request.ClientEmail))
        {
            contact = await clients.UpsertContactAsync(artist.Id, clientName ?? request.ClientEmail.Trim(), request.ClientEmail, null, artist.Language, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var start = request.StartsAt.ToUniversalTime();
        var appointment = new Appointment
        {
            ArtistId = artist.Id,
            LocationId = location.Id,
            ServiceOfferingId = service?.Id,
            ClientContactId = contact?.Id,
            ClientName = clientName ?? contact?.Name,
            Status = AppointmentStatus.Confirmed,
            Source = AppointmentSource.Artist,
            StartsAt = start,
            EndsAt = start.AddMinutes(request.DurationMinutes),
            OccupiedFrom = start.AddMinutes(-(service?.BufferBeforeMinutes ?? 0)),
            OccupiedUntil = start.AddMinutes(request.DurationMinutes + (service?.BufferAfterMinutes ?? 0)),
            TimeZone = location.TimeZone,
            Notes = notes,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await EnsureNoBlockAsync(artist.Id, appointment.OccupiedFrom, appointment.OccupiedUntil, cancellationToken);
        db.Appointments.Add(appointment);
        AddEvent(appointment.Id, "created", ActorKind.Artist, null, start);
        if (contact is not null && request.NotifyClient)
        {
            jobs.Email(EmailKinds.BookingConfirmedClient, appointment.Id);
        }

        if (contact is not null)
        {
            ScheduleReminder(appointment, now);
        }

        await SaveAppointmentAsync(artist.Id, cancellationToken);
        return await GetAsync(artist.Id, appointment.Id, cancellationToken);
    }

    public async Task<AppointmentDto> ConfirmAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var (artist, appointment) = await LoadAsync(userId, id, cancellationToken);
        if (appointment.Status != AppointmentStatus.Pending)
        {
            throw AppException.InvalidTransition("Only pending bookings can be confirmed.");
        }

        EnsureHoldAlive(appointment);
        var now = clock.GetUtcNow();
        appointment.Status = AppointmentStatus.Confirmed;
        appointment.HoldExpiresAt = null;
        appointment.UpdatedAt = now;
        AddEvent(appointment.Id, "confirmed", ActorKind.Artist);
        jobs.Email(EmailKinds.BookingConfirmedClient, appointment.Id);
        ScheduleReminder(appointment, now);
        await SaveAppointmentAsync(artist.Id, cancellationToken);
        return await GetAsync(artist.Id, id, cancellationToken);
    }

    /// <summary>Declines a pending booking or cancels a pending/confirmed one; frees the slot (and returns a linked session to planning).</summary>
    public async Task<AppointmentDto> CancelAsync(Guid userId, Guid id, CancelRequest request, CancellationToken cancellationToken)
    {
        var (artist, appointment) = await LoadAsync(userId, id, cancellationToken);
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
        {
            throw AppException.InvalidTransition("This booking is not active.");
        }

        var wasPending = appointment.Status == AppointmentStatus.Pending;
        await CancelCoreAsync(appointment, ActorKind.Artist, request.Reason, cancellationToken);
        if (request.NotifyClient && appointment.ClientContactId is not null)
        {
            jobs.Email(wasPending ? EmailKinds.BookingDeclinedClient : EmailKinds.BookingCancelledClient, appointment.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(artist.Id, id, cancellationToken);
    }

    public async Task CancelCoreAsync(Appointment appointment, ActorKind actor, string? reason, CancellationToken cancellationToken)
    {
        appointment.Status = AppointmentStatus.Cancelled;
        appointment.CancelReason = reason is { Length: > 500 } ? reason[..500] : reason?.Trim();
        appointment.HoldExpiresAt = null;
        appointment.UpdatedAt = clock.GetUtcNow();
        AddEvent(appointment.Id, "cancelled", actor, note: appointment.CancelReason);
        await ReleaseSessionAsync(appointment, SessionStatus.Planned, cancellationToken);
    }

    public async Task<AppointmentDto> RescheduleAsync(Guid userId, Guid id, RescheduleRequest request, CancellationToken cancellationToken)
    {
        var (artist, appointment) = await LoadAsync(userId, id, cancellationToken);
        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed))
        {
            throw AppException.InvalidTransition("Only active bookings can be moved.");
        }

        EnsureHoldAlive(appointment);

        var duration = request.DurationMinutes ?? (int)(appointment.EndsAt - appointment.StartsAt).TotalMinutes;
        if (duration is < 15 or > MaxDurationMinutes)
        {
            throw AppException.Validation("durationMinutes", "Use 15 minutes to 14 hours.");
        }

        if (request.LocationId is { } locationId && locationId != appointment.LocationId)
        {
            var location = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId && l.ArtistId == artist.Id, cancellationToken)
                ?? throw AppException.NotFound("Location");
            appointment.LocationId = location.Id;
            appointment.TimeZone = location.TimeZone;
        }

        var before = appointment.StartsAt - appointment.OccupiedFrom;
        var after = appointment.OccupiedUntil - appointment.EndsAt;
        var start = request.StartsAt.ToUniversalTime();
        var previous = appointment.StartsAt;
        appointment.StartsAt = start;
        appointment.EndsAt = start.AddMinutes(duration);
        appointment.OccupiedFrom = start - before;
        appointment.OccupiedUntil = appointment.EndsAt + after;
        appointment.UpdatedAt = clock.GetUtcNow();
        await EnsureNoBlockAsync(artist.Id, appointment.OccupiedFrom, appointment.OccupiedUntil, cancellationToken);
        AddEvent(appointment.Id, "rescheduled", ActorKind.Artist, previous, start);
        if (appointment.Status == AppointmentStatus.Confirmed)
        {
            ScheduleReminder(appointment, clock.GetUtcNow());
        }

        if (request.NotifyClient && appointment.ClientContactId is not null)
        {
            jobs.Email(EmailKinds.BookingRescheduledClient, appointment.Id);
        }

        await SaveAppointmentAsync(artist.Id, cancellationToken);
        return await GetAsync(artist.Id, id, cancellationToken);
    }

    public async Task<AppointmentDto> MarkAsync(Guid userId, Guid id, AppointmentStatus outcome, CancellationToken cancellationToken)
    {
        if (outcome is not (AppointmentStatus.Completed or AppointmentStatus.NoShow))
        {
            throw AppException.Validation("status", "Use Completed or NoShow.");
        }

        var (artist, appointment) = await LoadAsync(userId, id, cancellationToken);
        if (appointment.Status != AppointmentStatus.Confirmed)
        {
            throw AppException.InvalidTransition("Only confirmed bookings can be completed or marked as a no-show.");
        }

        appointment.Status = outcome;
        appointment.UpdatedAt = clock.GetUtcNow();
        AddEvent(appointment.Id, outcome == AppointmentStatus.Completed ? "completed" : "no_show", ActorKind.Artist);
        await ReleaseSessionAsync(appointment, outcome == AppointmentStatus.Completed ? SessionStatus.Completed : SessionStatus.Planned, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(artist.Id, id, cancellationToken);
    }

    /// <summary>Expires approval holds that ran out (all artists, or one artist before a booking insert). Notifies clients.</summary>
    public async Task<int> ExpireHoldsAsync(Guid? artistId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var expired = await db.Appointments
            .Where(a => a.Status == AppointmentStatus.Pending && a.HoldExpiresAt != null && a.HoldExpiresAt <= now && (artistId == null || a.ArtistId == artistId))
            .OrderBy(a => a.HoldExpiresAt).Take(200)
            .ToListAsync(cancellationToken);
        foreach (var appointment in expired)
        {
            appointment.Status = AppointmentStatus.Expired;
            appointment.UpdatedAt = now;
            AddEvent(appointment.Id, "expired", ActorKind.System);
            await ReleaseSessionAsync(appointment, SessionStatus.Planned, cancellationToken);
            if (appointment.ClientContactId is not null)
            {
                jobs.Email(EmailKinds.BookingExpiredClient, appointment.Id);
            }
        }

        if (expired.Count > 0)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // The artist confirmed one concurrently; the next sweep retries the rest.
                db.ChangeTracker.Clear();
                return 0;
            }
        }

        return expired.Count;
    }

    // ---------------- Queries ----------------

    public async Task<AppointmentDto> GetAsync(Guid artistId, Guid id, CancellationToken cancellationToken) =>
        (await QueryAsync(artistId, a => a.Id == id, cancellationToken)).SingleOrDefault() ?? throw AppException.NotFound("Appointment");

    public async Task<List<AppointmentDto>> QueryAsync(Guid artistId, System.Linq.Expressions.Expression<Func<Appointment, bool>> filter, CancellationToken cancellationToken)
    {
        var rows = await db.Appointments.AsNoTracking().Where(a => a.ArtistId == artistId).Where(filter)
            .OrderBy(a => a.StartsAt)
            .Select(a => new
            {
                A = a,
                ServiceTitle = db.Services.Where(s => s.Id == a.ServiceOfferingId).Select(s => s.Title).FirstOrDefault(),
                ClientEmail = db.ClientContacts.Where(c => c.Id == a.ClientContactId).Select(c => c.Email).FirstOrDefault(),
            })
            .Take(1000)
            .ToListAsync(cancellationToken);
        return rows.Select(r => ToDto(r.A, r.ServiceTitle, r.ClientEmail)).ToList();
    }

    public static AppointmentDto ToDto(Appointment a, string? serviceTitle, string? clientEmail) => new(
        a.Id, a.Status, a.Source, a.StartsAt, a.EndsAt, a.OccupiedFrom, a.OccupiedUntil, a.TimeZone, a.LocationId, a.ServiceOfferingId, serviceTitle,
        a.ProjectId, a.SessionId, a.ClientContactId, a.ClientName, clientEmail, a.Notes, a.HoldExpiresAt, a.CancelReason);

    // ---------------- Shared helpers ----------------

    /// <summary>Saves pending appointment changes. Expired holds are cleared first; the exclusion constraint is the final double-booking guard.</summary>
    public async Task SaveAppointmentAsync(Guid artistId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var expired = await db.Database.SqlQuery<Guid>($"""
            UPDATE appointments SET status = 'Expired', hold_expires_at = NULL, updated_at = {now}
            WHERE artist_id = {artistId} AND status = 'Pending' AND hold_expires_at IS NOT NULL AND hold_expires_at <= {now}
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);
        foreach (var id in expired)
        {
            AddEvent(id, "expired", ActorKind.System);
            jobs.Email(EmailKinds.BookingExpiredClient, id);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsOverlap(ex))
        {
            db.ChangeTracker.Clear();
            throw AppException.SlotUnavailable("That time overlaps another booking.");
        }
    }

    public async Task EnsureNoBlockAsync(Guid artistId, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        if (await availability.OverlapsBlockAsync(artistId, from, until, cancellationToken))
        {
            throw AppException.SlotUnavailable("That time overlaps a blocked period in your calendar.");
        }
    }

    public void AddEvent(Guid appointmentId, string kind, ActorKind actor, DateTimeOffset? from = null, DateTimeOffset? to = null, string? note = null) =>
        db.AppointmentEvents.Add(new AppointmentEvent { AppointmentId = appointmentId, Kind = kind, Actor = actor, FromStart = from, ToStart = to, Note = note, CreatedAt = clock.GetUtcNow() });

    /// <summary>Reminder 24h before. The handler re-checks status and start time, so stale reminders after a reschedule are skipped.</summary>
    public void ScheduleReminder(Appointment appointment, DateTimeOffset now)
    {
        if (appointment.ClientContactId is null)
        {
            return;
        }

        var at = appointment.StartsAt.AddHours(-24);
        if (at > now.AddMinutes(30))
        {
            jobs.Enqueue(JobTypes.AppointmentReminder, appointment.Id, new ReminderJob(appointment.Id, appointment.StartsAt), at, maxAttempts: 4);
        }
    }

    private async Task ReleaseSessionAsync(Appointment appointment, SessionStatus status, CancellationToken cancellationToken)
    {
        if (appointment.SessionId is null)
        {
            return;
        }

        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == appointment.SessionId, cancellationToken);
        if (session is null || session.AppointmentId != appointment.Id)
        {
            return;
        }

        session.Status = status;
        if (status == SessionStatus.Planned)
        {
            session.AppointmentId = null;
        }

        session.UpdatedAt = clock.GetUtcNow();
    }

    private async Task<(Artist Artist, Appointment Appointment)> LoadAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var appointment = await db.Appointments.FirstOrDefaultAsync(a => a.Id == id && a.ArtistId == artist.Id, cancellationToken)
            ?? throw AppException.NotFound("Appointment");
        return (artist, appointment);
    }

    private void EnsureHoldAlive(Appointment appointment)
    {
        if (appointment.Status == AppointmentStatus.Pending && appointment.HoldExpiresAt is { } hold && hold <= clock.GetUtcNow())
        {
            throw AppException.InvalidTransition("This request expired; the time was released.");
        }
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}

public sealed record ReminderJob(Guid AppointmentId, DateTimeOffset ExpectedStart);
