namespace PlexInk.Core.Common;

/// <summary>Stable, machine-readable error codes returned in RFC 9457 problem details.</summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string CsrfHeaderMissing = "csrf_header_missing";
    public const string OriginNotAllowed = "origin_not_allowed";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string StaleVersion = "stale_version";
    public const string SlotUnavailable = "slot_unavailable";
    public const string InvalidTransition = "invalid_transition";
    public const string DepositRequired = "deposit_required";
    public const string QuoteNotAcceptable = "quote_not_acceptable";
    public const string UndoNotAllowed = "undo_not_allowed";
    public const string EntitlementRequired = "entitlement_required";
    public const string ProfileRequired = "profile_required";
    public const string RateLimited = "rate_limited";
    public const string InvalidOrExpiredToken = "invalid_or_expired_token";
    public const string TooManyAttempts = "too_many_attempts";
    public const string AccountDisabled = "account_disabled";
    public const string EmailDeliveryFailed = "email_delivery_failed";
    public const string ImportFailed = "import_failed";
    public const string DevSignInDisabled = "dev_sign_in_disabled";
    public const string InternalError = "internal_error";
}

/// <summary>An expected, client-facing failure. Mapped to RFC 9457 problem details by the API.</summary>
public sealed class AppException(string code, int status, string title, string? detail = null) : Exception(detail ?? title)
{
    public string Code { get; } = code;

    public int Status { get; } = status;

    public string Title { get; } = title;

    public string? Detail { get; } = detail;

    public IDictionary<string, string[]>? Errors { get; init; }

    /// <summary>Extra machine-readable data (e.g. the conflicting session for a failed batch booking).</summary>
    public IDictionary<string, object?>? Extensions { get; init; }

    public TimeSpan? RetryAfter { get; init; }

    public static AppException NotFound(string what = "Resource") => new(ErrorCodes.NotFound, 404, $"{what} not found");

    public static AppException Validation(IDictionary<string, string[]> errors) =>
        new(ErrorCodes.ValidationFailed, 400, "One or more fields are invalid") { Errors = errors };

    public static AppException Validation(string field, string message) =>
        Validation(new Dictionary<string, string[]> { [field] = [message] });

    public static AppException Conflict(string detail) => new(ErrorCodes.Conflict, 409, "Conflict", detail);

    public static AppException Stale() =>
        new(ErrorCodes.StaleVersion, 409, "This item changed", "Someone (or another tab) changed this item. Reload and try again.");

    public static AppException InvalidTransition(string detail) => new(ErrorCodes.InvalidTransition, 409, "Not allowed right now", detail);

    public static AppException SlotUnavailable(string detail = "That time is no longer available.") =>
        new(ErrorCodes.SlotUnavailable, 409, "Time not available", detail);

    public static AppException Forbidden(string detail = "You are not allowed to do that.") => new(ErrorCodes.Forbidden, 403, "Forbidden", detail);
}

/// <summary>Collects field errors and throws a single validation exception.</summary>
public sealed class Validator
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public Validator Check(bool condition, string field, string message)
    {
        if (!condition)
        {
            if (!_errors.TryGetValue(field, out var list))
            {
                _errors[field] = list = [];
            }

            list.Add(message);
        }

        return this;
    }

    public string? Text(string? value, string field, int max, bool required = false)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        Check(!required || trimmed is not null, field, "This field is required.");
        Check(trimmed is null || trimmed.Length <= max, field, $"Use at most {max} characters.");
        return trimmed;
    }

    public void ThrowIfInvalid()
    {
        if (_errors.Count > 0)
        {
            throw AppException.Validation(_errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal));
        }
    }
}
