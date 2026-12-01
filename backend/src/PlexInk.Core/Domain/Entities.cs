namespace PlexInk.Core.Domain;

// ---------------- Identity ----------------

public sealed class User
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Email { get; set; } = string.Empty;

    public Language PreferredLanguage { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset? DisabledAt { get; set; }
}

public sealed class LoginToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Email { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public string CodeHash { get; set; } = string.Empty;

    public string? ReturnPath { get; set; }

    public Language Language { get; set; }

    public int FailedAttempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? ConsumedAt { get; set; }
}

public sealed class UserSession
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public User? User { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public string? UserAgent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastSeenAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}

// ---------------- Artist profile ----------------

/// <summary>An artist owns their profile, portfolio, clients and master calendar.</summary>
public sealed class Artist
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public string Slug { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Bio { get; set; }

    public string? InstagramHandle { get; set; }

    /// <summary>ISO 3166-1 alpha-2 (US or MX).</summary>
    public string Country { get; set; } = "US";

    /// <summary>ISO 4217 (USD or MXN).</summary>
    public string Currency { get; set; } = "USD";

    /// <summary>Home IANA timezone, used for all-day blocks and default display.</summary>
    public string TimeZone { get; set; } = "America/Los_Angeles";

    public Language Language { get; set; }

    public string ThemeKey { get; set; } = "ink";

    public string? CustomCssDraft { get; set; }

    public string? CustomCssPublished { get; set; }

    /// <summary>Pilot entitlement for the paid custom-CSS add-on (granted by an operator via CLI).</summary>
    public bool CustomCssEntitled { get; set; }

    public RequestView PreferredRequestView { get; set; } = RequestView.Swipe;

    public int DeclineNotifyDelayMinutes { get; set; } = 15;

    /// <summary>How long an approval-required booking holds the slot before expiring.</summary>
    public int ApprovalHoldHours { get; set; } = 48;

    public int SlotStepMinutes { get; set; } = 30;

    public bool AcceptingRequests { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; set; }
}

public sealed class PortfolioItem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string? Caption { get; set; }

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A place the artist tattoos: home studio, guest spot while travelling, private studio.</summary>
public sealed class Location
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Address { get; set; }

    public string? City { get; set; }

    public string Country { get; set; } = "US";

    public string TimeZone { get; set; } = "America/Los_Angeles";

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Weekly working window at a location, in the location's local wall-clock time. Rules with a date range are
/// <em>trip</em> rules: on any date covered by a trip rule, only trip rules apply (travel overrides home hours).
/// </summary>
public sealed class AvailabilityRule
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public Guid LocationId { get; set; }

    public DayOfWeek Day { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public DateOnly? ValidFrom { get; set; }

    public DateOnly? ValidUntil { get; set; }

    public string? Label { get; set; }
}

public sealed class ServiceOffering
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public ServiceKind Kind { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferBeforeMinutes { get; set; }

    public int BufferAfterMinutes { get; set; }

    public int MinLeadMinutes { get; set; } = 12 * 60;

    public int MaxHorizonDays { get; set; } = 90;

    public BookingMode BookingMode { get; set; }

    public DepositKind DepositKind { get; set; }

    /// <summary>Minor units for <see cref="DepositKind.Fixed"/>, whole percent for <see cref="DepositKind.Percent"/>.</summary>
    public long DepositValue { get; set; }

    public long? PriceMinor { get; set; }

    public bool Active { get; set; } = true;

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

// ---------------- Calendar ----------------

public sealed class TimeBlock
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    public bool AllDay { get; set; }

    public string? Title { get; set; }

    public BlockSource Source { get; set; }

    public Guid? IcalFeedId { get; set; }

    public string? ExternalUid { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>An imported calendar (e.g. Google Calendar's secret iCal address). Events become busy blocks.</summary>
public sealed class IcalFeed
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Encrypted feed URL (private calendar addresses are secrets). Null for one-off file imports.</summary>
    public string? UrlEncrypted { get; set; }

    public string? UrlHint { get; set; }

    public int LastEventCount { get; set; }

    public DateTimeOffset? LastImportedAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Appointment
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public Guid LocationId { get; set; }

    public Guid? ServiceOfferingId { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid? SessionId { get; set; }

    public Guid? ClientContactId { get; set; }

    public string? ClientName { get; set; }

    public AppointmentStatus Status { get; set; }

    public AppointmentSource Source { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    /// <summary>Start minus buffer: the instant from which the artist is busy. Guarded by an exclusion constraint.</summary>
    public DateTimeOffset OccupiedFrom { get; set; }

    public DateTimeOffset OccupiedUntil { get; set; }

    public string TimeZone { get; set; } = string.Empty;

    public DateTimeOffset? HoldExpiresAt { get; set; }

    public string? Notes { get; set; }

    public string? IdempotencyKey { get; set; }

    public string? CancelReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; set; }
}

public sealed class AppointmentEvent
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AppointmentId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public ActorKind Actor { get; set; }

    public DateTimeOffset? FromStart { get; set; }

    public DateTimeOffset? ToStart { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

// ---------------- Clients and requests ----------------

/// <summary>A client of one artist (clients are artist-owned; never shared across artists).</summary>
public sealed class ClientContact
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public Language Language { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Secure client link. Contact-wide links are only ever delivered by email (proof of inbox ownership); links handed
/// back to a browser after a form submission are scoped to that single request or appointment.
/// </summary>
public sealed class ClientAccessToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ClientContactId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public Guid? RequestId { get; set; }

    public Guid? AppointmentId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class TattooRequest
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public Guid ClientContactId { get; set; }

    public string ClientName { get; set; } = string.Empty;

    public string Idea { get; set; } = string.Empty;

    public string Placement { get; set; } = string.Empty;

    /// <summary>Optional oval on the Front/Back body diagram; coordinates are normalized to the diagram (0–1).</summary>
    public BodyView? MarkView { get; set; }

    public double? MarkX { get; set; }

    public double? MarkY { get; set; }

    public double? MarkWidth { get; set; }

    public double? MarkHeight { get; set; }

    public string Size { get; set; } = string.Empty;

    public string Style { get; set; } = "Unsure";

    public ColorPreference Color { get; set; }

    public bool IsCoverUp { get; set; }

    public long? BudgetMinor { get; set; }

    public string? BudgetCurrency { get; set; }

    public string? DateFlexibility { get; set; }

    public string? PreferredDates { get; set; }

    public Language Language { get; set; }

    public TriageStatus TriageStatus { get; set; }

    public bool IsRead { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public DateTimeOffset ConsentAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset LastActivityAt { get; set; }

    public uint Version { get; set; }
}

public sealed class RequestImage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class RequestAction
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public Guid ActorUserId { get; set; }

    public TriageAction Action { get; set; }

    public TriageStatus PreviousStatus { get; set; }

    public TriageStatus NewStatus { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public Guid? UndoesActionId { get; set; }

    public DateTimeOffset? UndoneAt { get; set; }

    public DateTimeOffset? NotificationSentAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class Message
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public MessageSender Sender { get; set; }

    public string Body { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

// ---------------- Projects, quotes, deposits, sessions ----------------

public sealed class TattooProject
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ArtistId { get; set; }

    public Guid RequestId { get; set; }

    public Guid ClientContactId { get; set; }

    public string Currency { get; set; } = "USD";

    public DateTimeOffset? CancelledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; set; }
}

/// <summary>An immutable-once-sent quote revision. Clients accept an exact revision.</summary>
public sealed class QuoteRevision
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ProjectId { get; set; }

    public int Number { get; set; }

    public QuoteStatus Status { get; set; }

    public long TotalMinor { get; set; }

    public string Currency { get; set; } = "USD";

    public DepositKind DepositKind { get; set; }

    public long DepositValue { get; set; }

    public long DepositMinor { get; set; }

    public int? EstimatedSessions { get; set; }

    public string? Notes { get; set; }

    public string? Terms { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; set; }
}

/// <summary>Deposit paid outside PlexInk (payment link or in person); only counts once the artist reconciles it.</summary>
public sealed class DepositRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ProjectId { get; set; }

    public Guid QuoteRevisionId { get; set; }

    public long AmountMinor { get; set; }

    public string Currency { get; set; } = "USD";

    public PaymentMethod Method { get; set; }

    public string? Reference { get; set; }

    /// <summary>Payee snapshot at record time (immutable).</summary>
    public string PayeeName { get; set; } = string.Empty;

    public DepositStatus Status { get; set; }

    public DateTimeOffset? ReconciledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class TattooSession
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ProjectId { get; set; }

    public int Number { get; set; }

    public int DurationMinutes { get; set; }

    public Guid? LocationId { get; set; }

    public string? Notes { get; set; }

    public SessionStatus Status { get; set; }

    /// <summary>Current appointment (unique). Cancelled/no-show appointments are kept in history with SessionId set.</summary>
    public Guid? AppointmentId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public uint Version { get; set; }
}

// ---------------- Infrastructure ----------------

public sealed class BackgroundJob
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string JobType { get; set; } = string.Empty;

    public Guid AggregateId { get; set; }

    public string? PayloadJson { get; set; }

    public JobStatus Status { get; set; }

    public int AttemptCount { get; set; }

    public int MaxAttempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public string? LeaseOwner { get; set; }

    public DateTimeOffset? LeaseExpiresAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}
