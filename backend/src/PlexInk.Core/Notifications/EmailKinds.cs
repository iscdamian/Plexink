namespace PlexInk.Core.Notifications;

/// <summary>Notification kinds. Suffix says who receives it.</summary>
public static class EmailKinds
{
    public const string RequestReceivedClient = "request_received_client";
    public const string RequestNewArtist = "request_new_artist";
    public const string RequestDeclinedClient = "request_declined_client";
    public const string MessageClient = "message_client";
    public const string MessageArtist = "message_artist";
    public const string QuoteSentClient = "quote_sent_client";
    public const string QuoteDecidedArtist = "quote_decided_artist";
    public const string DepositConfirmedClient = "deposit_confirmed_client";
    public const string SessionsScheduledClient = "sessions_scheduled_client";
    public const string BookingConfirmedClient = "booking_confirmed_client";
    public const string BookingPendingClient = "booking_pending_client";
    public const string BookingNewArtist = "booking_new_artist";
    public const string BookingDeclinedClient = "booking_declined_client";
    public const string BookingCancelledClient = "booking_cancelled_client";
    public const string BookingCancelledArtist = "booking_cancelled_artist";
    public const string BookingExpiredClient = "booking_expired_client";
    public const string BookingRescheduledClient = "booking_rescheduled_client";
}
