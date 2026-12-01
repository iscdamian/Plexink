namespace PlexInk.Core.Domain;

public enum Language
{
    En,
    Es,
}

public enum RequestView
{
    Swipe,
    Inbox,
    Pipeline,
}

public enum ServiceKind
{
    Consultation,
    TattooSession,
}

public enum BookingMode
{
    RequestOnly,
    ApprovalRequired,
    Instant,
}

public enum DepositKind
{
    None,
    Fixed,
    Percent,
}

public enum BlockSource
{
    Manual,
    Ical,
}

public enum AppointmentStatus
{
    Pending,
    Confirmed,
    Completed,
    Cancelled,
    NoShow,
    Expired,
}

public enum AppointmentSource
{
    PublicBooking,
    Artist,
    Session,
}

public enum ActorKind
{
    Artist,
    Client,
    System,
}

public enum BodyView
{
    Front,
    Back,
}

public enum ColorPreference
{
    BlackAndGrey,
    Color,
    Unsure,
}

public enum TriageStatus
{
    New,
    Saved,
    Interested,
    Declined,
}

public enum TriageAction
{
    Save,
    Interested,
    SuperLike,
    Decline,
    Undo,
}

public enum MessageSender
{
    Artist,
    Client,
}

public enum QuoteStatus
{
    Draft,
    Sent,
    Accepted,
    Rejected,
    Superseded,
    Expired,
}

public enum PaymentMethod
{
    ExternalLink,
    Offline,
}

public enum DepositStatus
{
    Recorded,
    Reconciled,
    Voided,
}

public enum SessionStatus
{
    Planned,
    Scheduled,
    Completed,
    Cancelled,
}

public enum JobStatus
{
    Pending,
    Running,
    Succeeded,
    Failed,
}

/// <summary>Derived from facts (quotes, deposits, sessions); never stored.</summary>
public enum ProjectStatus
{
    Quoting,
    AwaitingClient,
    AwaitingDeposit,
    ReadyToSchedule,
    Scheduled,
    Completed,
    Cancelled,
}
