using Microsoft.EntityFrameworkCore;
using PlexInk.Core.Artists;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Media;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Projects;
using PlexInk.Core.Security;

namespace PlexInk.Core.Requests;

public sealed record IntakeRequest(
    string? Name,
    string? Email,
    string? Phone,
    string? Idea,
    string? Placement,
    string? Size,
    string? Style,
    ColorPreference? Color,
    bool IsCoverUp,
    long? BudgetMinor,
    string? DateFlexibility,
    string? PreferredDates,
    Language? Language,
    bool Consent,
    string? IdempotencyKey,
    PlacementMark? Mark = null);

/// <summary>Oval on the body diagram. X/Y is the centre, Width/Height the size; all normalized to the diagram (0–1). Left/right are the client's anatomical sides.</summary>
public sealed record PlacementMark(BodyView View, double X, double Y, double Width, double Height)
{
    public static PlacementMark? From(TattooRequest r) =>
        r.MarkView is { } view && r.MarkX is { } x && r.MarkY is { } y && r.MarkWidth is { } w && r.MarkHeight is { } h ? new(view, x, y, w, h) : null;
}

public sealed record IntakeResult(Guid RequestId, string PortalToken);

public sealed record RequestCard(
    Guid Id,
    string ClientName,
    string Idea,
    string Placement,
    PlacementMark? Mark,
    string Size,
    string Style,
    ColorPreference Color,
    bool IsCoverUp,
    long? BudgetMinor,
    string? BudgetCurrency,
    string? PreferredDates,
    TriageStatus TriageStatus,
    string Stage,
    bool IsRead,
    Guid? ProjectId,
    IReadOnlyList<string> ImageUrls,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    uint Version);

public sealed record MessageDto(Guid Id, MessageSender Sender, string Body, DateTimeOffset CreatedAt);

public sealed record ActionDto(Guid Id, TriageAction Action, TriageStatus PreviousStatus, TriageStatus NewStatus, DateTimeOffset CreatedAt, DateTimeOffset? UndoneAt, bool CanUndo);

public sealed record RequestDetail(
    RequestCard Request,
    string ClientEmail,
    string? ClientPhone,
    Language Language,
    string? DateFlexibility,
    IReadOnlyList<MessageDto> Messages,
    IReadOnlyList<ActionDto> Actions);

public sealed record TriageCommand(TriageAction Action, string? IdempotencyKey, uint? ExpectedVersion);

public sealed record TriageResult(RequestCard Request, Guid ActionId, bool Undoable);

/// <summary>Tattoo requests: public intake, swipe/inbox/pipeline triage with idempotent, undoable actions, and messaging.</summary>
public sealed class RequestService(
    PlexInkDbContext db,
    ClientLinks clients,
    MediaService media,
    ProjectService projects,
    JobQueue jobs,
    TimeProvider clock)
{
    public static readonly IReadOnlyList<string> Styles =
        ["Unsure", "Fine line", "Blackwork", "Traditional", "Neo-traditional", "Realism", "Japanese", "Script", "Geometric", "Watercolor", "Tribal", "Chicano", "Other"];

    public async Task<IntakeResult> SubmitAsync(string slug, IntakeRequest request, IReadOnlyList<byte[]> images, CancellationToken cancellationToken)
    {
        var artist = await db.PublicArtistAsync(slug, cancellationToken);
        if (!artist.AcceptingRequests)
        {
            throw AppException.InvalidTransition("This artist isn't taking new requests right now.");
        }

        var v = new Validator();
        var name = v.Text(request.Name, "name", 120, required: true);
        v.Check(EmailAddress.IsValid(request.Email), "email", "Enter a valid email address.");
        var phone = v.Text(request.Phone, "phone", 40);
        var idea = v.Text(request.Idea, "idea", 4000, required: true);
        var placement = v.Text(request.Placement, "placement", 120, required: true);
        var size = v.Text(request.Size, "size", 120, required: true);
        var style = v.Text(request.Style, "style", 60) ?? "Unsure";
        var flexibility = v.Text(request.DateFlexibility, "dateFlexibility", 200);
        var preferred = v.Text(request.PreferredDates, "preferredDates", 500);
        v.Check(request.BudgetMinor is null or (>= 0 and <= Money.MaxMinor), "budgetMinor", "Enter a valid budget.");
        v.Check(request.Consent, "consent", "Please accept to send your request.");
        if (request.Mark is { } m)
        {
            v.Check(Enum.IsDefined(m.View) && m.X is >= 0 and <= 1 && m.Y is >= 0 and <= 1 && m.Width is >= 0.01 and <= 1 && m.Height is >= 0.01 and <= 1, "mark", "The body diagram mark is invalid.");
        }

        v.Check(images.Count <= MediaService.MaxReferenceImages, "images", $"Attach up to {MediaService.MaxReferenceImages} images.");
        var key = v.Text(request.IdempotencyKey, "idempotencyKey", 100, required: true);
        v.ThrowIfInvalid();

        var email = EmailAddress.Normalize(request.Email!);
        var replay = await db.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.ArtistId == artist.Id && r.IdempotencyKey == key, cancellationToken);
        if (replay is not null)
        {
            return await ReplayAsync(replay, email, cancellationToken);
        }

        var language = request.Language ?? artist.Language;
        var contact = await clients.UpsertContactAsync(artist.Id, name!, email, phone, language, cancellationToken);
        var now = clock.GetUtcNow();
        var entity = new TattooRequest
        {
            ArtistId = artist.Id,
            ClientContactId = contact.Id,
            ClientName = name!,
            Idea = idea!,
            Placement = placement!,
            MarkView = request.Mark?.View,
            MarkX = request.Mark is null ? null : Math.Round(request.Mark.X, 4),
            MarkY = request.Mark is null ? null : Math.Round(request.Mark.Y, 4),
            MarkWidth = request.Mark is null ? null : Math.Round(request.Mark.Width, 4),
            MarkHeight = request.Mark is null ? null : Math.Round(request.Mark.Height, 4),
            Size = size!,
            Style = style,
            Color = request.Color ?? ColorPreference.Unsure,
            IsCoverUp = request.IsCoverUp,
            BudgetMinor = request.BudgetMinor,
            BudgetCurrency = request.BudgetMinor is null ? null : artist.Currency,
            DateFlexibility = flexibility,
            PreferredDates = preferred,
            Language = language,
            TriageStatus = TriageStatus.New,
            IdempotencyKey = key!,
            ConsentAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            LastActivityAt = now,
        };
        db.Requests.Add(entity);
        for (var i = 0; i < images.Count; i++)
        {
            db.RequestImages.Add(await media.StoreReferenceAsync(artist.Id, entity.Id, images[i], i, cancellationToken));
        }

        var token = clients.Issue(contact.Id, requestId: entity.Id);
        jobs.Email(EmailKinds.RequestReceivedClient, entity.Id);
        jobs.Email(EmailKinds.RequestNewArtist, entity.Id);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            var existing = await db.Requests.AsNoTracking().FirstOrDefaultAsync(r => r.ArtistId == artist.Id && r.IdempotencyKey == key, cancellationToken)
                ?? throw AppException.Conflict("Please try again.");
            return await ReplayAsync(existing, email, cancellationToken);
        }

        return new IntakeResult(entity.Id, token);
    }

    private async Task<IntakeResult> ReplayAsync(TattooRequest existing, string email, CancellationToken cancellationToken)
    {
        var contact = await db.ClientContacts.AsNoTracking().FirstAsync(c => c.Id == existing.ClientContactId, cancellationToken);
        if (contact.Email != email)
        {
            throw AppException.Conflict("This submission was already used. Reload the page and try again.");
        }

        var token = clients.Issue(contact.Id, requestId: existing.Id);
        await db.SaveChangesAsync(cancellationToken);
        return new IntakeResult(existing.Id, token);
    }

    // ---------------- Artist views ----------------

    /// <summary>One list for all three views (Swipe = New, oldest first; Inbox; Pipeline = grouped by derived stage).</summary>
    public async Task<List<RequestCard>> ListAsync(Guid userId, bool includeDeclined, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var requests = await db.Requests.AsNoTracking()
            .Where(r => r.ArtistId == artist.Id && (includeDeclined || r.TriageStatus != TriageStatus.Declined))
            .OrderByDescending(r => r.LastActivityAt).Take(500)
            .ToListAsync(cancellationToken);
        return await CardsAsync(requests, cancellationToken);
    }

    public async Task<RequestDetail> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == id && r.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Request");
        if (!request.IsRead)
        {
            await db.Requests.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.IsRead, true), cancellationToken);
            await db.Entry(request).ReloadAsync(cancellationToken);
        }

        return await DetailAsync(request, cancellationToken);
    }

    private async Task<RequestDetail> DetailAsync(TattooRequest request, CancellationToken cancellationToken)
    {
        var contact = await db.ClientContacts.AsNoTracking().FirstAsync(c => c.Id == request.ClientContactId, cancellationToken);
        var messages = await MessagesAsync(request.Id, cancellationToken);
        var actions = await db.RequestActions.AsNoTracking().Where(a => a.RequestId == request.Id).OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);
        var latest = actions.LastOrDefault(a => a.UndoneAt is null && a.Action != TriageAction.Undo);
        var card = (await CardsAsync([request], cancellationToken)).Single();
        return new RequestDetail(
            card,
            contact.Email,
            contact.Phone,
            request.Language,
            request.DateFlexibility,
            messages,
            actions.Select(a => new ActionDto(a.Id, a.Action, a.PreviousStatus, a.NewStatus, a.CreatedAt, a.UndoneAt, latest?.Id == a.Id)).ToList());
    }

    public async Task<List<MessageDto>> MessagesAsync(Guid requestId, CancellationToken cancellationToken) =>
        await db.Messages.AsNoTracking().Where(m => m.RequestId == requestId).OrderBy(m => m.CreatedAt)
            .Select(m => new MessageDto(m.Id, m.Sender, m.Body, m.CreatedAt)).ToListAsync(cancellationToken);

    // ---------------- Triage ----------------

    public async Task<TriageResult> TriageAsync(Guid userId, Guid id, TriageCommand command, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var key = command.IdempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length > 100)
        {
            throw AppException.Validation("idempotencyKey", "Missing idempotency key.");
        }

        if (command.Action == TriageAction.Undo)
        {
            throw AppException.Validation("action", "Use the undo endpoint.");
        }

        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == id && r.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Request");
        var replay = await db.RequestActions.AsNoTracking().FirstOrDefaultAsync(a => a.RequestId == id && a.IdempotencyKey == key, cancellationToken);
        if (replay is not null)
        {
            return new TriageResult((await CardsAsync([request], cancellationToken)).Single(), replay.Id, replay.UndoneAt is null);
        }

        if (command.ExpectedVersion is { } expected && expected != request.Version)
        {
            throw AppException.Stale();
        }

        if (command.Action == TriageAction.SuperLike && await db.Projects.AnyAsync(p => p.RequestId == id, cancellationToken))
        {
            // Already super-liked (project exists): a repeat is a no-op, never a second undoable action.
            var last = await db.RequestActions.AsNoTracking()
                .Where(a => a.RequestId == id && a.Action == TriageAction.SuperLike && a.UndoneAt == null)
                .OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync(cancellationToken);
            return new TriageResult((await CardsAsync([request], cancellationToken)).Single(), last?.Id ?? Guid.Empty, false);
        }

        var previous = request.TriageStatus;
        var next = (command.Action, previous) switch
        {
            (TriageAction.Save, TriageStatus.New) => TriageStatus.Saved,
            (TriageAction.Interested, TriageStatus.New or TriageStatus.Saved) => TriageStatus.Interested,
            (TriageAction.SuperLike, TriageStatus.New or TriageStatus.Saved or TriageStatus.Interested) => TriageStatus.Interested,
            (TriageAction.Decline, TriageStatus.New or TriageStatus.Saved or TriageStatus.Interested) => TriageStatus.Declined,
            _ => throw AppException.InvalidTransition($"Can't {command.Action} a request that is {previous}."),
        };

        var now = clock.GetUtcNow();
        if (command.Action == TriageAction.Decline && await projects.HasCommitmentsAsync(request.Id, cancellationToken))
        {
            throw AppException.InvalidTransition("This request has an accepted quote or deposits. Cancel the project instead.");
        }

        if (command.Action == TriageAction.SuperLike)
        {
            await projects.EnsureProjectAsync(artist, request, cancellationToken);
        }

        request.TriageStatus = next;
        request.IsRead = true;
        request.UpdatedAt = now;
        request.LastActivityAt = now;
        var action = new RequestAction
        {
            RequestId = request.Id,
            ActorUserId = userId,
            Action = command.Action,
            PreviousStatus = previous,
            NewStatus = next,
            IdempotencyKey = key,
            CreatedAt = now,
        };
        db.RequestActions.Add(action);
        if (command.Action == TriageAction.Decline)
        {
            // Delayed so the artist can undo before the client hears anything.
            jobs.Enqueue(JobTypes.DeclineNotice, request.Id, new DeclineNoticeJob(request.Id, action.Id), now.AddMinutes(artist.DeclineNotifyDelayMinutes), maxAttempts: 6);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Stale();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // Concurrent replay of the same command.
            db.ChangeTracker.Clear();
            var winner = await db.RequestActions.AsNoTracking().FirstAsync(a => a.RequestId == id && a.IdempotencyKey == key, cancellationToken);
            var current = await db.Requests.AsNoTracking().FirstAsync(r => r.Id == id, cancellationToken);
            return new TriageResult((await CardsAsync([current], cancellationToken)).Single(), winner.Id, winner.UndoneAt is null);
        }

        return new TriageResult((await CardsAsync([request], cancellationToken)).Single(), action.Id, true);
    }

    /// <summary>Undoes the latest action, unless its effect already reached the client (decline email sent or quote sent).</summary>
    public async Task<RequestCard> UndoAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == id && r.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Request");
        var latest = await db.RequestActions
            .Where(a => a.RequestId == id && a.UndoneAt == null && a.Action != TriageAction.Undo)
            .OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (latest is null || latest.NewStatus != request.TriageStatus)
        {
            throw new AppException(ErrorCodes.UndoNotAllowed, 409, "Nothing to undo");
        }

        if (latest.Action == TriageAction.Decline && latest.NotificationSentAt is not null)
        {
            throw new AppException(ErrorCodes.UndoNotAllowed, 409, "Can't undo", "The client was already told. Send them a message instead.");
        }

        if (latest.Action == TriageAction.SuperLike && !await projects.RemoveIfPristineAsync(request.Id, cancellationToken))
        {
            throw new AppException(ErrorCodes.UndoNotAllowed, 409, "Can't undo", "A quote was already sent for this request.");
        }

        var now = clock.GetUtcNow();
        latest.UndoneAt = now;
        request.TriageStatus = latest.PreviousStatus;
        request.UpdatedAt = now;
        db.RequestActions.Add(new RequestAction
        {
            RequestId = id,
            ActorUserId = userId,
            Action = TriageAction.Undo,
            PreviousStatus = latest.NewStatus,
            NewStatus = latest.PreviousStatus,
            IdempotencyKey = "undo:" + latest.Id,
            UndoesActionId = latest.Id,
            CreatedAt = now,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || DbErrors.IsUniqueViolation(ex))
        {
            throw AppException.Stale();
        }

        return (await CardsAsync([request], cancellationToken)).Single();
    }

    // ---------------- Messages ----------------

    public async Task<MessageDto> ArtistMessageAsync(Guid userId, Guid requestId, string? body, CancellationToken cancellationToken)
    {
        var artist = await db.RequireArtistAsync(userId, cancellationToken);
        var request = await db.Requests.FirstOrDefaultAsync(r => r.Id == requestId && r.ArtistId == artist.Id, cancellationToken) ?? throw AppException.NotFound("Request");
        var message = AddMessage(request, MessageSender.Artist, body);
        jobs.Email(EmailKinds.MessageClient, message.Id);
        await db.SaveChangesAsync(cancellationToken);
        return new MessageDto(message.Id, message.Sender, message.Body, message.CreatedAt);
    }

    public Message AddMessage(TattooRequest request, MessageSender sender, string? body)
    {
        var text = body?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 4000)
        {
            throw AppException.Validation("body", "Write a message (up to 4000 characters).");
        }

        var now = clock.GetUtcNow();
        var message = new Message { RequestId = request.Id, Sender = sender, Body = text, CreatedAt = now };
        db.Messages.Add(message);
        request.LastActivityAt = now;
        if (sender == MessageSender.Client)
        {
            request.IsRead = false;
        }

        return message;
    }

    // ---------------- Cards ----------------

    public async Task<List<RequestCard>> CardsAsync(IReadOnlyList<TattooRequest> requests, CancellationToken cancellationToken)
    {
        var ids = requests.Select(r => r.Id).ToList();
        var images = await db.RequestImages.AsNoTracking().Where(i => ids.Contains(i.RequestId)).OrderBy(i => i.SortOrder)
            .Select(i => new { i.RequestId, i.Id }).ToListAsync(cancellationToken);
        var stages = await projects.StagesAsync(ids, cancellationToken);
        return requests.Select(r =>
        {
            var hasProject = stages.TryGetValue(r.Id, out var project);
            var stage = r.TriageStatus == TriageStatus.Interested && hasProject ? project.Status.ToString() : r.TriageStatus.ToString();
            return new RequestCard(
                r.Id, r.ClientName, r.Idea, r.Placement, PlacementMark.From(r), r.Size, r.Style, r.Color, r.IsCoverUp, r.BudgetMinor, r.BudgetCurrency, r.PreferredDates,
                r.TriageStatus, stage, r.IsRead, hasProject ? project.ProjectId : null,
                images.Where(i => i.RequestId == r.Id).Select(i => MediaService.RequestImageUrl(i.Id)).ToList(),
                r.CreatedAt, r.LastActivityAt, r.Version);
        }).ToList();
    }
}

public sealed record DeclineNoticeJob(Guid RequestId, Guid ActionId);
