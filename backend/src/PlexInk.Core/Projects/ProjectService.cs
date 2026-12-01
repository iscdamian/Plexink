using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Scheduling;

namespace PlexInk.Core.Projects;

public sealed record QuoteDraftRequest(
    long TotalMinor,
    DepositKind DepositKind,
    long DepositValue,
    int? EstimatedSessions,
    string? Notes,
    string? Terms,
    int? ValidDays);

public sealed record QuoteDto(
    Guid Id,
    int Number,
    QuoteStatus Status,
    long TotalMinor,
    string Currency,
    DepositKind DepositKind,
    long DepositValue,
    long DepositMinor,
    int? EstimatedSessions,
    string? Notes,
    string? Terms,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? DecidedAt,
    uint Version);

public sealed record DepositRequest(long AmountMinor, PaymentMethod Method, string? Reference, bool Reconciled);

public sealed record DepositDto(Guid Id, Guid QuoteRevisionId, long AmountMinor, string Currency, PaymentMethod Method, string? Reference, string PayeeName, DepositStatus Status, DateTimeOffset? ReconciledAt, DateTimeOffset CreatedAt);

public sealed record SessionRequest(int DurationMinutes, Guid? LocationId, string? Notes);

public sealed record SessionDto(
    Guid Id,
    int Number,
    int DurationMinutes,
    Guid? LocationId,
    string? Notes,
    SessionStatus Status,
    Guid? AppointmentId,
    DateTimeOffset? StartsAt,
    string? TimeZone,
    uint Version);

public sealed record ProjectDto(
    Guid Id,
    Guid RequestId,
    string ClientName,
    string ClientEmail,
    string Idea,
    string Currency,
    ProjectStatus Status,
    long DepositRequiredMinor,
    long DepositReconciledMinor,
    bool DepositSatisfied,
    IReadOnlyList<QuoteDto> Quotes,
    IReadOnlyList<DepositDto> Deposits,
    IReadOnlyList<SessionDto> Sessions,
    DateTimeOffset? CancelledAt,
    uint Version);

public enum ScheduleMode
{
    /// <summary>Every session gets booked, or none does.</summary>
    AllOrNothing,

    /// <summary>Book what fits; report the rest.</summary>
    Progressive,
}

public sealed record ScheduleItem(Guid SessionId, DateTimeOffset StartsAt, Guid? LocationId);

public sealed record ScheduleSessionsRequest(IReadOnlyList<ScheduleItem> Items, ScheduleMode Mode, bool NotifyClient = true);

public sealed record ScheduleItemResult(Guid SessionId, Guid? AppointmentId, string? Error);

public sealed record ScheduleSessionsResult(IReadOnlyList<ScheduleItemResult> Items, ProjectDto Project);

/// <summary>Per-request project: quote revisions, deposit records (outside payments, reconciled by the artist) and multi-session scheduling.</summary>
public sealed class ProjectService(PlexInkDbContext db, BookingService booking, JobQueue jobs, TimeProvider clock)
{
    public const int MaxSessions = 20;

    // ---------------- Used by request triage ----------------

    public async Task<Dictionary<Guid, (Guid ProjectId, ProjectStatus Status)>> StagesAsync(IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken)
    {
        var projects = await db.Projects.AsNoTracking().Where(p => requestIds.Contains(p.RequestId)).ToListAsync(cancellationToken);
        if (projects.Count == 0)
        {
            return [];
        }

        var facts = await FactsAsync(projects.Select(p => p.Id).ToList(), cancellationToken);
        return projects.ToDictionary(p => p.RequestId, p => (p.Id, Derive(p, facts[p.Id]).Status));
    }

    /// <summary>Opens the request's project with a first draft quote (idempotent: returns the existing project).</summary>
    public async Task<TattooProject> EnsureProjectAsync(Artist artist, TattooRequest request, CancellationToken cancellationToken)
    {
        var existing = db.Projects.Local.FirstOrDefault(p => p.RequestId == request.Id)
            ?? await db.Projects.FirstOrDefaultAsync(p => p.RequestId == request.Id, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var now = clock.GetUtcNow();
        var project = new TattooProject
        {
            ArtistId = artist.Id,
            RequestId = request.Id,
            ClientContactId = request.ClientContactId,
            Currency = artist.Currency,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Projects.Add(project);
        var template = await db.Services.AsNoTracking()
            .Where(s => s.ArtistId == artist.Id && s.Kind == ServiceKind.TattooSession && s.Active)
            .OrderBy(s => s.SortOrder).FirstOrDefaultAsync(cancellationToken);
        var kind = template?.DepositKind ?? DepositKind.Percent;
        var value = template?.DepositValue ?? 20;
        var total = template?.PriceMinor ?? 0;
        db.Quotes.Add(new QuoteRevision
        {
            ProjectId = project.Id,
            Number = 1,
            Status = QuoteStatus.Draft,
            Currency = artist.Currency,
            TotalMinor = total,
            DepositKind = kind,
            DepositValue = value,
            DepositMinor = Money.Deposit(total, kind, value),
            EstimatedSessions = 1,
            CreatedAt = now,
            UpdatedAt = now,
        });
        db.Sessions.Add(new TattooSession
        {
            ProjectId = project.Id,
            Number = 1,
            DurationMinutes = template?.DurationMinutes ?? 180,
            Status = SessionStatus.Planned,
            CreatedAt = now,
            UpdatedAt = now,
        });
        return project;
    }

    /// <summary>Removes a project created by Super Like if nothing reached the client yet. Returns false otherwise.</summary>
    public async Task<bool> RemoveIfPristineAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.RequestId == requestId, cancellationToken);
        if (project is null)
        {
            return true;
        }

        var touched = await db.Quotes.AnyAsync(q => q.ProjectId == project.Id && q.Status != QuoteStatus.Draft, cancellationToken)
            || await db.Deposits.AnyAsync(d => d.ProjectId == project.Id, cancellationToken)
            || await db.Sessions.AnyAsync(s => s.ProjectId == project.Id && s.AppointmentId != null, cancellationToken)
            || await db.Appointments.AnyAsync(a => a.ProjectId == project.Id, cancellationToken);
        if (touched)
        {
            return false;
        }

        db.Quotes.RemoveRange(await db.Quotes.Where(q => q.ProjectId == project.Id).ToListAsync(cancellationToken));
        db.Sessions.RemoveRange(await db.Sessions.Where(s => s.ProjectId == project.Id).ToListAsync(cancellationToken));
        db.Projects.Remove(project);
        return true;
    }

    public async Task<bool> HasCommitmentsAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.Projects.Where(p => p.RequestId == requestId).AnyAsync(
            p => db.Quotes.Any(q => q.ProjectId == p.Id && q.Status == QuoteStatus.Accepted)
                || db.Deposits.Any(d => d.ProjectId == p.Id && d.Status != DepositStatus.Voided),
            cancellationToken);

    // ---------------- Artist project page ----------------

    /// <summary>Opens (or returns) the project for an Interested request.</summary>
    public async Task<ProjectDto> OpenForRequestAsync(Guid userId, Guid requestId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == requestId && r.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Request");
        if (request.TriageStatus != TriageStatus.Interested)
        {
            throw AppException.InvalidTransition("Mark the request as Interested first.");
        }

        var project = await EnsureProjectAsync(artist, request, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            project = await db.Projects.AsNoTracking().FirstAsync(p => p.RequestId == requestId, cancellationToken);
        }

        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    public async Task<ProjectDto> GetForUserAsync(Guid userId, Guid projectId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        return await GetAsync(artist.Id, projectId, cancellationToken);
    }

    public async Task<ProjectDto> GetAsync(Guid artistId, Guid projectId, CancellationToken cancellationToken)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId && p.ArtistId == artistId, cancellationToken)
            ?? throw AppException.NotFound("Project");
        var request = await db.Requests.AsNoTracking().FirstAsync(r => r.Id == project.RequestId, cancellationToken);
        var contact = await db.ClientContacts.AsNoTracking().FirstAsync(c => c.Id == project.ClientContactId, cancellationToken);
        var facts = (await FactsAsync([project.Id], cancellationToken))[project.Id];
        var (status, required, reconciled) = Derive(project, facts);
        var starts = await db.Appointments.AsNoTracking()
            .Where(a => a.ProjectId == project.Id && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Completed))
            .Select(a => new { a.Id, a.StartsAt, a.TimeZone }).ToListAsync(cancellationToken);
        return new ProjectDto(
            project.Id,
            project.RequestId,
            request.ClientName,
            contact.Email,
            request.Idea,
            project.Currency,
            status,
            required,
            reconciled,
            reconciled >= required,
            facts.Quotes.OrderByDescending(q => q.Number).Select(ToDto).ToList(),
            facts.Deposits.OrderBy(d => d.CreatedAt).Select(ToDto).ToList(),
            facts.Sessions.OrderBy(s => s.Number).Select(s =>
            {
                var appointment = starts.FirstOrDefault(a => a.Id == s.AppointmentId);
                return new SessionDto(s.Id, s.Number, s.DurationMinutes, s.LocationId, s.Notes, s.Status, s.AppointmentId, appointment?.StartsAt, appointment?.TimeZone, s.Version);
            }).ToList(),
            project.CancelledAt,
            project.Version);
    }

    // ---------------- Quotes ----------------

    /// <summary>Edits the current draft, creating a new revision when the latest one was already sent.</summary>
    public async Task<ProjectDto> SaveDraftAsync(Guid userId, Guid projectId, QuoteDraftRequest request, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var v = new Validator();
        v.Check(request.TotalMinor is >= 0 and <= Money.MaxMinor, "totalMinor", "Enter a valid price.");
        v.Check(request.DepositKind != DepositKind.Percent || request.DepositValue is >= 0 and <= 100, "depositValue", "Use 0–100%.");
        v.Check(request.DepositKind != DepositKind.Fixed || (request.DepositValue >= 0 && request.DepositValue <= request.TotalMinor), "depositValue", "The deposit can't exceed the total.");
        v.Check(request.EstimatedSessions is null or (>= 1 and <= MaxSessions), "estimatedSessions", $"Use 1–{MaxSessions}.");
        v.Check(request.ValidDays is null or (>= 1 and <= 365), "validDays", "Use 1–365 days.");
        var notes = v.Text(request.Notes, "notes", 4000);
        var terms = v.Text(request.Terms, "terms", 4000);
        v.ThrowIfInvalid();

        if (await db.Quotes.AnyAsync(q => q.ProjectId == project.Id && q.Status == QuoteStatus.Accepted, cancellationToken))
        {
            throw AppException.InvalidTransition("The client already accepted a quote.");
        }

        var now = clock.GetUtcNow();
        var draft = await db.Quotes.Where(q => q.ProjectId == project.Id && q.Status == QuoteStatus.Draft).FirstOrDefaultAsync(cancellationToken);
        if (draft is null)
        {
            var number = (await db.Quotes.Where(q => q.ProjectId == project.Id).MaxAsync(q => (int?)q.Number, cancellationToken) ?? 0) + 1;
            draft = new QuoteRevision { ProjectId = project.Id, Number = number, Status = QuoteStatus.Draft, Currency = project.Currency, CreatedAt = now };
            db.Quotes.Add(draft);
        }

        var depositValue = request.DepositKind == DepositKind.None ? 0 : request.DepositValue;
        draft.TotalMinor = request.TotalMinor;
        draft.DepositKind = request.DepositKind;
        draft.DepositValue = depositValue;
        draft.DepositMinor = Money.Deposit(request.TotalMinor, request.DepositKind, depositValue);
        draft.EstimatedSessions = request.EstimatedSessions;
        draft.Notes = notes;
        draft.Terms = terms;
        draft.ExpiresAt = request.ValidDays is { } days ? now.AddDays(days) : null;
        draft.UpdatedAt = now;
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    /// <summary>Sends the draft; earlier sent revisions become Superseded so the client can only accept the latest.</summary>
    public async Task<ProjectDto> SendQuoteAsync(Guid userId, Guid projectId, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var quotes = await db.Quotes.Where(q => q.ProjectId == project.Id).ToListAsync(cancellationToken);
        if (quotes.Any(q => q.Status == QuoteStatus.Accepted))
        {
            throw AppException.InvalidTransition("The client already accepted a quote.");
        }

        var draft = quotes.FirstOrDefault(q => q.Status == QuoteStatus.Draft) ?? throw AppException.InvalidTransition("There's no draft to send.");
        if (draft.TotalMinor <= 0)
        {
            throw AppException.Validation("totalMinor", "Set a price before sending.");
        }

        var now = clock.GetUtcNow();
        foreach (var sent in quotes.Where(q => q.Status == QuoteStatus.Sent))
        {
            sent.Status = QuoteStatus.Superseded;
            sent.UpdatedAt = now;
        }

        draft.Status = QuoteStatus.Sent;
        draft.SentAt = now;
        if (draft.ExpiresAt is { } expires && expires <= now)
        {
            draft.ExpiresAt = null;
        }

        draft.UpdatedAt = now;
        project.UpdatedAt = now;
        await TouchRequestAsync(project.RequestId, now, cancellationToken);
        jobs.Email(EmailKinds.QuoteSentClient, draft.Id);
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    /// <summary>Client accepts or rejects an exact revision (from the client portal).</summary>
    public async Task<QuoteDto> DecideAsync(Guid contactId, Guid quoteId, bool accept, CancellationToken cancellationToken)
    {
        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == quoteId, cancellationToken) ?? throw AppException.NotFound("Quote");
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == quote.ProjectId && p.ClientContactId == contactId, cancellationToken)
            ?? throw AppException.NotFound("Quote");
        var now = clock.GetUtcNow();
        if (project.CancelledAt is not null || quote.Status != QuoteStatus.Sent)
        {
            throw new AppException(ErrorCodes.QuoteNotAcceptable, 409, "This quote can't be changed", "It was replaced, withdrawn, or already answered. Reload to see the latest.");
        }

        if (quote.ExpiresAt is { } expires && expires <= now)
        {
            quote.Status = QuoteStatus.Expired;
            quote.UpdatedAt = now;
            await SaveAsync(cancellationToken);
            throw new AppException(ErrorCodes.QuoteNotAcceptable, 409, "This quote expired", "Ask the artist for an updated quote.");
        }

        quote.Status = accept ? QuoteStatus.Accepted : QuoteStatus.Rejected;
        quote.DecidedAt = now;
        quote.UpdatedAt = now;
        project.UpdatedAt = now;
        await TouchRequestAsync(project.RequestId, now, cancellationToken, unread: true);
        jobs.Email(EmailKinds.QuoteDecidedArtist, quote.Id);
        await SaveAsync(cancellationToken);
        return ToDto(quote);
    }

    // ---------------- Deposits ----------------

    public async Task<ProjectDto> RecordDepositAsync(Guid userId, Guid projectId, DepositRequest request, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var v = new Validator();
        v.Check(request.AmountMinor is > 0 and <= Money.MaxMinor, "amountMinor", "Enter the amount received.");
        var reference = v.Text(request.Reference, "reference", 200);
        v.ThrowIfInvalid();

        var accepted = await db.Quotes.FirstOrDefaultAsync(q => q.ProjectId == project.Id && q.Status == QuoteStatus.Accepted, cancellationToken)
            ?? throw AppException.InvalidTransition("Deposits are recorded against an accepted quote.");
        var now = clock.GetUtcNow();
        var wasSatisfied = await IsDepositSatisfiedAsync(project.Id, accepted, cancellationToken);
        db.Deposits.Add(new DepositRecord
        {
            ProjectId = project.Id,
            QuoteRevisionId = accepted.Id,
            AmountMinor = request.AmountMinor,
            Currency = accepted.Currency,
            Method = request.Method,
            Reference = reference,
            PayeeName = artist.DisplayName,
            Status = request.Reconciled ? DepositStatus.Reconciled : DepositStatus.Recorded,
            ReconciledAt = request.Reconciled ? now : null,
            CreatedAt = now,
        });
        project.UpdatedAt = now;
        await SaveAsync(cancellationToken);
        await NotifyIfNowSatisfiedAsync(project, accepted, wasSatisfied, cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    public async Task<ProjectDto> ReconcileDepositAsync(Guid userId, Guid projectId, Guid depositId, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var deposit = await db.Deposits.FirstOrDefaultAsync(d => d.Id == depositId && d.ProjectId == project.Id, cancellationToken) ?? throw AppException.NotFound("Deposit");
        if (deposit.Status != DepositStatus.Recorded)
        {
            throw AppException.InvalidTransition($"This deposit is {deposit.Status}.");
        }

        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.Id == deposit.QuoteRevisionId, cancellationToken);
        var wasSatisfied = await IsDepositSatisfiedAsync(project.Id, quote, cancellationToken);
        deposit.Status = DepositStatus.Reconciled;
        deposit.ReconciledAt = clock.GetUtcNow();
        project.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(cancellationToken);
        await NotifyIfNowSatisfiedAsync(project, quote, wasSatisfied, cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    public async Task<ProjectDto> VoidDepositAsync(Guid userId, Guid projectId, Guid depositId, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var deposit = await db.Deposits.FirstOrDefaultAsync(d => d.Id == depositId && d.ProjectId == project.Id, cancellationToken) ?? throw AppException.NotFound("Deposit");
        if (deposit.Status == DepositStatus.Voided)
        {
            return await GetAsync(artist.Id, project.Id, cancellationToken);
        }

        deposit.Status = DepositStatus.Voided;
        project.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    private async Task<bool> IsDepositSatisfiedAsync(Guid projectId, QuoteRevision accepted, CancellationToken cancellationToken)
    {
        var reconciled = await db.Deposits
            .Where(d => d.ProjectId == projectId && d.QuoteRevisionId == accepted.Id && d.Status == DepositStatus.Reconciled)
            .SumAsync(d => d.AmountMinor, cancellationToken);
        return reconciled >= accepted.DepositMinor;
    }

    private async Task NotifyIfNowSatisfiedAsync(TattooProject project, QuoteRevision accepted, bool wasSatisfied, CancellationToken cancellationToken)
    {
        if (!wasSatisfied && accepted.DepositMinor > 0 && await IsDepositSatisfiedAsync(project.Id, accepted, cancellationToken))
        {
            jobs.Email(EmailKinds.DepositConfirmedClient, project.Id);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    // ---------------- Sessions ----------------

    public async Task<ProjectDto> AddSessionAsync(Guid userId, Guid projectId, SessionRequest request, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        await ValidateSessionAsync(artist.Id, request, cancellationToken);
        var sessions = await db.Sessions.Where(s => s.ProjectId == project.Id).ToListAsync(cancellationToken);
        if (sessions.Count >= MaxSessions)
        {
            throw AppException.Validation("sessions", $"Up to {MaxSessions} sessions per project.");
        }

        var now = clock.GetUtcNow();
        db.Sessions.Add(new TattooSession
        {
            ProjectId = project.Id,
            Number = sessions.Select(s => s.Number).DefaultIfEmpty(0).Max() + 1,
            DurationMinutes = request.DurationMinutes,
            LocationId = request.LocationId,
            Notes = request.Notes?.Trim(),
            Status = SessionStatus.Planned,
            CreatedAt = now,
            UpdatedAt = now,
        });
        project.UpdatedAt = now;
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    public async Task<ProjectDto> UpdateSessionAsync(Guid userId, Guid projectId, Guid sessionId, SessionRequest request, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        await ValidateSessionAsync(artist.Id, request, cancellationToken);
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.ProjectId == project.Id, cancellationToken) ?? throw AppException.NotFound("Session");
        if (session.Status != SessionStatus.Planned)
        {
            throw AppException.InvalidTransition("Move the appointment from the agenda instead.");
        }

        session.DurationMinutes = request.DurationMinutes;
        session.LocationId = request.LocationId;
        session.Notes = request.Notes?.Trim();
        session.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    public async Task<ProjectDto> DeleteSessionAsync(Guid userId, Guid projectId, Guid sessionId, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.ProjectId == project.Id, cancellationToken) ?? throw AppException.NotFound("Session");
        if (session.Status != SessionStatus.Planned)
        {
            throw AppException.InvalidTransition("Cancel the appointment first.");
        }

        if (await db.Appointments.AnyAsync(a => a.SessionId == session.Id, cancellationToken))
        {
            session.Status = SessionStatus.Cancelled;
            session.UpdatedAt = clock.GetUtcNow();
        }
        else
        {
            db.Sessions.Remove(session);
        }

        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    private async Task ValidateSessionAsync(Guid artistId, SessionRequest request, CancellationToken cancellationToken)
    {
        var v = new Validator();
        v.Check(request.DurationMinutes is >= 15 and <= BookingService.MaxDurationMinutes, "durationMinutes", "Use 15 minutes to 14 hours.");
        v.Text(request.Notes, "notes", 1000);
        v.ThrowIfInvalid();
        if (request.LocationId is { } id && !await db.Locations.AnyAsync(l => l.Id == id && l.ArtistId == artistId, cancellationToken))
        {
            throw AppException.NotFound("Location");
        }
    }

    /// <summary>
    /// Books planned sessions as confirmed appointments. Gate: an accepted quote and a satisfied deposit. Conflicts are
    /// pre-checked so the response names the failing session; the exclusion constraint remains the final guard.
    /// </summary>
    public async Task<ScheduleSessionsResult> ScheduleAsync(Guid userId, Guid projectId, ScheduleSessionsRequest request, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        if (request.Items is not { Count: > 0 } || request.Items.Count > MaxSessions || request.Items.Select(i => i.SessionId).Distinct().Count() != request.Items.Count)
        {
            throw AppException.Validation("items", "Pick a time for each session (once each).");
        }

        var accepted = await db.Quotes.AsNoTracking().FirstOrDefaultAsync(q => q.ProjectId == project.Id && q.Status == QuoteStatus.Accepted, cancellationToken)
            ?? throw new AppException(ErrorCodes.DepositRequired, 409, "Quote not accepted", "The client needs to accept a quote before sessions can be booked.");
        if (!await IsDepositSatisfiedAsync(project.Id, accepted, cancellationToken))
        {
            throw new AppException(ErrorCodes.DepositRequired, 409, "Deposit pending", "Reconcile the deposit before booking sessions.");
        }

        var ids = request.Items.Select(i => i.SessionId).ToList();
        var sessions = await db.Sessions.Where(s => s.ProjectId == project.Id && ids.Contains(s.Id)).ToListAsync(cancellationToken);
        if (sessions.Count != ids.Count)
        {
            throw AppException.NotFound("Session");
        }

        if (sessions.FirstOrDefault(s => s.Status != SessionStatus.Planned) is { } booked)
        {
            throw AppException.InvalidTransition($"Session {booked.Number} is already {booked.Status}.");
        }

        var locations = await db.Locations.AsNoTracking().Where(l => l.ArtistId == artist.Id).ToDictionaryAsync(l => l.Id, cancellationToken);
        var defaultLocation = locations.Values.Where(l => l.IsActive).OrderBy(l => l.CreatedAt).FirstOrDefault();
        var now = clock.GetUtcNow();
        var planned = new List<(TattooSession Session, Appointment Appointment)>();
        var errors = new Dictionary<Guid, string>();
        foreach (var item in request.Items)
        {
            var session = sessions.First(s => s.Id == item.SessionId);
            var locationId = item.LocationId ?? session.LocationId ?? defaultLocation?.Id;
            if (locationId is null || !locations.TryGetValue(locationId.Value, out var location))
            {
                errors[session.Id] = "Pick a location.";
                continue;
            }

            var start = item.StartsAt.ToUniversalTime();
            if (start <= now)
            {
                errors[session.Id] = "Pick a future time.";
                continue;
            }

            var appointment = new Appointment
            {
                ArtistId = artist.Id,
                LocationId = location.Id,
                ProjectId = project.Id,
                SessionId = session.Id,
                ClientContactId = project.ClientContactId,
                ClientName = await db.Requests.Where(r => r.Id == project.RequestId).Select(r => r.ClientName).FirstAsync(cancellationToken),
                Status = AppointmentStatus.Confirmed,
                Source = AppointmentSource.Session,
                StartsAt = start,
                EndsAt = start.AddMinutes(session.DurationMinutes),
                OccupiedFrom = start,
                OccupiedUntil = start.AddMinutes(session.DurationMinutes),
                TimeZone = location.TimeZone,
                Notes = session.Notes,
                CreatedAt = now,
                UpdatedAt = now,
            };
            var busy = await booking.Availability.BusyAsync(artist.Id, appointment.OccupiedFrom, appointment.OccupiedUntil, now, null, cancellationToken);
            if (busy.Count > 0)
            {
                errors[session.Id] = "Overlaps another booking or blocked time.";
                continue;
            }

            if (planned.Any(p => p.Appointment.OccupiedFrom < appointment.OccupiedUntil && p.Appointment.OccupiedUntil > appointment.OccupiedFrom))
            {
                errors[session.Id] = "Overlaps another session in this batch.";
                continue;
            }

            planned.Add((session, appointment));
        }

        if (request.Mode == ScheduleMode.AllOrNothing && errors.Count > 0)
        {
            throw new AppException(ErrorCodes.SlotUnavailable, 409, "Some sessions don't fit", "Nothing was booked. Fix the highlighted sessions and try again.")
            {
                Extensions = new Dictionary<string, object?> { ["sessions"] = errors.Select(e => new { sessionId = e.Key, error = e.Value }).ToList() },
            };
        }

        var results = new List<ScheduleItemResult>();
        if (request.Mode == ScheduleMode.AllOrNothing)
        {
            foreach (var (session, appointment) in planned)
            {
                Attach(session, appointment, request.NotifyClient, now);
            }

            await booking.SaveAppointmentAsync(artist.Id, cancellationToken);
            results.AddRange(planned.Select(p => new ScheduleItemResult(p.Session.Id, p.Appointment.Id, null)));
        }
        else
        {
            foreach (var (session, appointment) in planned)
            {
                try
                {
                    var tracked = await db.Sessions.FirstAsync(s => s.Id == session.Id, cancellationToken);
                    Attach(tracked, appointment, request.NotifyClient, now);
                    await booking.SaveAppointmentAsync(artist.Id, cancellationToken);
                    results.Add(new ScheduleItemResult(session.Id, appointment.Id, null));
                }
                catch (AppException ex) when (ex.Code == ErrorCodes.SlotUnavailable)
                {
                    results.Add(new ScheduleItemResult(session.Id, null, ex.Detail));
                }
                catch (DbUpdateConcurrencyException)
                {
                    db.ChangeTracker.Clear();
                    results.Add(new ScheduleItemResult(session.Id, null, "This session changed. Reload and try again."));
                }
            }

            results.AddRange(errors.Select(e => new ScheduleItemResult(e.Key, null, e.Value)));
        }

        return new ScheduleSessionsResult(results, await GetAsync(artist.Id, project.Id, cancellationToken));
    }

    private void Attach(TattooSession session, Appointment appointment, bool notify, DateTimeOffset now)
    {
        db.Appointments.Add(appointment);
        session.Status = SessionStatus.Scheduled;
        session.AppointmentId = appointment.Id;
        session.UpdatedAt = now;
        booking.AddEvent(appointment.Id, "created", ActorKind.Artist, null, appointment.StartsAt);
        booking.ScheduleReminder(appointment, now);
        if (notify)
        {
            jobs.Email(EmailKinds.SessionsScheduledClient, appointment.ProjectId!.Value, appointment.Id);
        }
    }

    /// <summary>Cancels the project and its future appointments (deposit handling stays with the artist, outside PlexInk).</summary>
    public async Task<ProjectDto> CancelAsync(Guid userId, Guid projectId, bool notifyClient, CancellationToken cancellationToken)
    {
        var (artist, project) = await LoadAsync(userId, projectId, cancellationToken);
        if (project.CancelledAt is not null)
        {
            return await GetAsync(artist.Id, project.Id, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var active = await db.Appointments
            .Where(a => a.ProjectId == project.Id && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed))
            .ToListAsync(cancellationToken);
        foreach (var appointment in active)
        {
            await booking.CancelCoreAsync(appointment, ActorKind.Artist, "Project cancelled", cancellationToken);
            if (notifyClient)
            {
                jobs.Email(EmailKinds.BookingCancelledClient, appointment.Id);
            }
        }

        foreach (var session in await db.Sessions.Where(s => s.ProjectId == project.Id && s.Status != SessionStatus.Completed).ToListAsync(cancellationToken))
        {
            session.Status = SessionStatus.Cancelled;
            session.AppointmentId = null;
            session.UpdatedAt = now;
        }

        foreach (var quote in await db.Quotes.Where(q => q.ProjectId == project.Id && (q.Status == QuoteStatus.Sent || q.Status == QuoteStatus.Draft)).ToListAsync(cancellationToken))
        {
            quote.Status = QuoteStatus.Superseded;
            quote.UpdatedAt = now;
        }

        project.CancelledAt = now;
        project.UpdatedAt = now;
        await SaveAsync(cancellationToken);
        return await GetAsync(artist.Id, project.Id, cancellationToken);
    }

    // ---------------- Derivation ----------------

    public sealed record Facts(List<QuoteRevision> Quotes, List<DepositRecord> Deposits, List<TattooSession> Sessions);

    public async Task<Dictionary<Guid, Facts>> FactsAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken cancellationToken)
    {
        var quotes = await db.Quotes.AsNoTracking().Where(q => projectIds.Contains(q.ProjectId)).ToListAsync(cancellationToken);
        var deposits = await db.Deposits.AsNoTracking().Where(d => projectIds.Contains(d.ProjectId)).ToListAsync(cancellationToken);
        var sessions = await db.Sessions.AsNoTracking().Where(s => projectIds.Contains(s.ProjectId)).ToListAsync(cancellationToken);
        return projectIds.ToDictionary(
            id => id,
            id => new Facts(
                quotes.Where(q => q.ProjectId == id).ToList(),
                deposits.Where(d => d.ProjectId == id).ToList(),
                sessions.Where(s => s.ProjectId == id).ToList()));
    }

    /// <summary>Project status is derived from facts; it is never stored, so it can't drift.</summary>
    public static (ProjectStatus Status, long Required, long Reconciled) Derive(TattooProject project, Facts facts)
    {
        var accepted = facts.Quotes.FirstOrDefault(q => q.Status == QuoteStatus.Accepted);
        var required = accepted?.DepositMinor ?? 0;
        var reconciled = accepted is null ? 0 : facts.Deposits.Where(d => d.QuoteRevisionId == accepted.Id && d.Status == DepositStatus.Reconciled).Sum(d => d.AmountMinor);
        if (project.CancelledAt is not null)
        {
            return (ProjectStatus.Cancelled, required, reconciled);
        }

        if (accepted is null)
        {
            return (facts.Quotes.Any(q => q.Status == QuoteStatus.Sent) ? ProjectStatus.AwaitingClient : ProjectStatus.Quoting, required, reconciled);
        }

        if (reconciled < required)
        {
            return (ProjectStatus.AwaitingDeposit, required, reconciled);
        }

        var live = facts.Sessions.Where(s => s.Status != SessionStatus.Cancelled).ToList();
        if (live.Count > 0 && live.All(s => s.Status == SessionStatus.Completed))
        {
            return (ProjectStatus.Completed, required, reconciled);
        }

        return (live.Any(s => s.Status == SessionStatus.Scheduled) ? ProjectStatus.Scheduled : ProjectStatus.ReadyToSchedule, required, reconciled);
    }

    public static QuoteDto ToDto(QuoteRevision q) => new(
        q.Id, q.Number, q.Status, q.TotalMinor, q.Currency, q.DepositKind, q.DepositValue, q.DepositMinor, q.EstimatedSessions, q.Notes, q.Terms, q.ExpiresAt, q.SentAt, q.DecidedAt, q.Version);

    public static DepositDto ToDto(DepositRecord d) => new(d.Id, d.QuoteRevisionId, d.AmountMinor, d.Currency, d.Method, d.Reference, d.PayeeName, d.Status, d.ReconciledAt, d.CreatedAt);

    // ---------------- Helpers ----------------

    private async Task<(Artist Artist, TattooProject Project)> LoadAsync(Guid userId, Guid projectId, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId && p.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Project");
        return (artist, project);
    }

    private async Task TouchRequestAsync(Guid requestId, DateTimeOffset now, CancellationToken cancellationToken, bool unread = false)
    {
        var request = await db.Requests.FirstAsync(r => r.Id == requestId, cancellationToken);
        request.LastActivityAt = now;
        if (unread)
        {
            request.IsRead = false;
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Stale();
        }
    }
}
