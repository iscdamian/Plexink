using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PlexInk.Core.Auth;
using PlexInk.Core.Common;
using PlexInk.Core.Notifications;

namespace PlexInk.Api.Http;

public static class Cookies
{
    public const string Session = "pi_session";

    public static void SetSession(HttpContext context, string token, DateTimeOffset expiresAt)
    {
        var auth = context.RequestServices.GetRequiredService<AuthSettings>();
        context.Response.Cookies.Append(Session, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = auth.SecureCookies,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = expiresAt,
            IsEssential = true,
        });
    }

    public static void ClearSession(HttpContext context)
    {
        var auth = context.RequestServices.GetRequiredService<AuthSettings>();
        context.Response.Cookies.Delete(Session, new CookieOptions { HttpOnly = true, Secure = auth.SecureCookies, SameSite = SameSiteMode.Lax, Path = "/" });
    }
}

public static class PrincipalExtensions
{
    private const string ItemKey = "plexink.principal";

    public static void SetPrincipal(this HttpContext context, SessionPrincipal principal) => context.Items[ItemKey] = principal;

    public static SessionPrincipal? Principal(this HttpContext context) => context.Items.TryGetValue(ItemKey, out var p) ? p as SessionPrincipal : null;

    public static SessionPrincipal RequireUser(this HttpContext context) => context.Principal() ?? throw ApiProblems.Unauthenticated();

    public static Guid UserId(this HttpContext context) => context.RequireUser().UserId;
}

/// <summary>Resolves the session cookie into a principal and refreshes sliding sessions.</summary>
public sealed class SessionAuthenticationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AuthService auth)
    {
        var token = context.Request.Cookies[Cookies.Session];
        if (!string.IsNullOrEmpty(token) && token.Length <= 200)
        {
            var principal = await auth.AuthenticateAsync(token, context.RequestAborted);
            if (principal is null)
            {
                Cookies.ClearSession(context);
            }
            else
            {
                context.SetPrincipal(principal);
                if (principal.Refreshed)
                {
                    Cookies.SetSession(context, token, principal.ExpiresAt);
                }
            }
        }

        await next(context);
    }
}

/// <summary>CSRF defence for unsafe requests: a custom header (forces a CORS preflight cross-site) plus an Origin allow-list.</summary>
public sealed class CsrfMiddleware(RequestDelegate next, AppSettings settings)
{
    public const string HeaderName = "X-Requested-With";
    public const string HeaderValue = "PlexInk";

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (IsUnsafe(request.Method) && request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.Equals(request.Headers[HeaderName], HeaderValue, StringComparison.Ordinal))
            {
                await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.CsrfHeaderMissing, 403, "Request blocked", "Missing X-Requested-With header."));
                return;
            }

            var origin = request.Headers.Origin.ToString();
            if (!string.IsNullOrEmpty(origin) && !settings.AllowedOrigins.Contains(origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase))
            {
                await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.OriginNotAllowed, 403, "Request blocked", "Origin not allowed."));
                return;
            }
        }

        await next(context);
    }

    private static bool IsUnsafe(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method));
}

/// <summary>RFC 9457 problem details.</summary>
public sealed class ProblemBody
{
    public required string Type { get; init; }

    public required string Title { get; init; }

    public required int Status { get; init; }

    public string? Detail { get; init; }

    public required string Code { get; init; }

    public string? TraceId { get; init; }

    public IDictionary<string, string[]>? Errors { get; init; }

    [System.Text.Json.Serialization.JsonExtensionData]
    public IDictionary<string, object?>? Extensions { get; init; }
}

public static class ApiProblems
{
    public const string TypeBase = "https://plexink.app/problems/";

    public static async Task WriteAsync(HttpContext context, AppException ex)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = ex.Status;
        context.Response.ContentType = "application/problem+json";
        context.Response.Headers.CacheControl = "no-store";
        if (ex.RetryAfter is { } retry)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var body = new ProblemBody
        {
            Type = TypeBase + ex.Code,
            Title = ex.Title,
            Status = ex.Status,
            Detail = ex.Detail,
            Code = ex.Code,
            TraceId = Activity.Current?.Id ?? context.TraceIdentifier,
            Errors = ex.Errors,
            Extensions = ex.Extensions,
        };

        var options = context.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        await JsonSerializer.SerializeAsync(context.Response.Body, body, options, context.RequestAborted);
    }

    public static AppException Unauthenticated() =>
        new(ErrorCodes.Unauthenticated, 401, "Sign in required", "Please sign in to continue.");

    public static AppException RateLimited(TimeSpan? retryAfter) =>
        new(ErrorCodes.RateLimited, 429, "Too many requests", "Please wait a moment and try again.") { RetryAfter = retryAfter };
}

/// <summary>Maps every exception to a safe problem-details response. Internal details are logged, never returned.</summary>
public sealed class ExceptionMappingMiddleware(RequestDelegate next, ILogger<ExceptionMappingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client went away.
        }
        catch (AppException ex)
        {
            await ApiProblems.WriteAsync(context, ex);
        }
        catch (DbUpdateConcurrencyException)
        {
            await ApiProblems.WriteAsync(context, AppException.Stale());
        }
        catch (BadHttpRequestException ex)
        {
            logger.LogInformation("Bad request: {Message}", ex.Message);
            var status = ex.StatusCode == StatusCodes.Status413PayloadTooLarge ? 413 : 400;
            await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.ValidationFailed, status, "The request could not be read", "The request body or parameters are malformed."));
        }
        catch (InvalidDataException ex)
        {
            logger.LogInformation("Bad form: {Message}", ex.Message);
            await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.ValidationFailed, 400, "The request could not be read", "The upload is malformed or too large."));
        }
        catch (EmailDeliveryException ex)
        {
            logger.LogError(ex, "Email delivery failed");
            await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.EmailDeliveryFailed, 503, "Email could not be sent", "Please try again in a few minutes."));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            await ApiProblems.WriteAsync(context, new AppException(ErrorCodes.InternalError, 500, "Something went wrong", "An unexpected error occurred. Please try again."));
        }
    }
}

public static class RateLimitPolicies
{
    public const string MagicLink = "magic-link";
    public const string Verify = "verify";
    public const string PublicWrite = "public-write";
    public const string Upload = "upload";

    /// <summary>Per-client-IP limits. Per-email sign-in limits are enforced in the core.</summary>
    public static IServiceCollection AddPlexInkRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                ctx.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                    ? RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx), _ => Window(600, TimeSpan.FromMinutes(1)))
                    : RateLimitPartition.GetNoLimiter("unlimited"));

            Add(options, MagicLink, 20, TimeSpan.FromHours(1));
            Add(options, Verify, 30, TimeSpan.FromMinutes(15));
            Add(options, PublicWrite, 20, TimeSpan.FromMinutes(10));
            Add(options, Upload, 60, TimeSpan.FromMinutes(10));

            options.OnRejected = async (context, _) =>
            {
                TimeSpan? retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var r) ? r : null;
                await ApiProblems.WriteAsync(context.HttpContext, ApiProblems.RateLimited(retryAfter ?? TimeSpan.FromSeconds(60)));
            };
        });
        return services;
    }

    private static void Add(RateLimiterOptions options, string name, int permits, TimeSpan window) =>
        options.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx), _ => Window(permits, window)));

    private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) => new()
    {
        PermitLimit = permits,
        Window = window,
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    private static string ClientKey(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? IPAddress.None.ToString();
}

public static class EndpointFilters
{
    public static TBuilder RequireSignedIn<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            ctx.HttpContext.RequireUser();
            return await next(ctx);
        });
}

public static class Uploads
{
    /// <summary>Raises the body limit for one upload endpoint (the global limit stays small).</summary>
    public static void AllowBody(HttpContext context, long bytes)
    {
        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = bytes;
        }
    }

    public static async Task<byte[]> ReadAsync(IFormFile file, long max, CancellationToken cancellationToken)
    {
        if (file.Length > max)
        {
            throw AppException.Validation("file", $"Files must be under {max / (1024 * 1024)} MB.");
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}
