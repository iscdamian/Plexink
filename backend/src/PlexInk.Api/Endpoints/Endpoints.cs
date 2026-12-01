using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using PlexInk.Api.Http;
using PlexInk.Core.Artists;
using PlexInk.Core.Auth;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Media;
using PlexInk.Core.Projects;
using PlexInk.Core.Requests;
using PlexInk.Core.Scheduling;

namespace PlexInk.Api.Endpoints;

public sealed record CssRequest(string? Css);

public sealed record MessageRequest(string? Body);

public sealed record ReasonRequest(string? Reason);

public sealed record CancelProjectRequest(bool NotifyClient = true);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/auth");

        g.MapPost("/magic-link", (MagicLinkRequest body, AuthService auth, CancellationToken ct) => auth.RequestMagicLinkAsync(body, ct))
            .RequireRateLimiting(RateLimitPolicies.MagicLink);

        g.MapPost("/verify", async (VerifyRequest body, HttpContext ctx, AuthService auth, CancellationToken ct) =>
        {
            var result = await auth.VerifyAsync(body, ctx.Request.Headers.UserAgent.ToString(), ct);
            Cookies.SetSession(ctx, result.SessionToken, result.ExpiresAt);
            return result.Response;
        }).RequireRateLimiting(RateLimitPolicies.Verify);

        g.MapPost("/dev-sign-in", async (DevSignInRequest body, HttpContext ctx, AuthService auth, CancellationToken ct) =>
        {
            var result = await auth.DevSignInAsync(body, ctx.Request.Headers.UserAgent.ToString(), ct);
            Cookies.SetSession(ctx, result.SessionToken, result.ExpiresAt);
            return result.Response;
        });

        g.MapPost("/logout", async (HttpContext ctx, AuthService auth, CancellationToken ct) =>
        {
            if (ctx.Principal() is { } principal)
            {
                await auth.LogoutAsync(principal.SessionId, ct);
            }

            Cookies.ClearSession(ctx);
            return Results.NoContent();
        });

        g.MapGet("/me", (HttpContext ctx, AuthService auth, CancellationToken ct) => auth.GetMeAsync(ctx.UserId(), ct));
    }
}

public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/public");

        g.MapGet("/artists/{slug}", (string slug, PublicProfileService profiles, CancellationToken ct) => profiles.GetAsync(slug, ct));

        g.MapGet("/artists/{slug}/slots", (string slug, Guid service, Guid? location, DateOnly from, DateOnly to, PublicProfileService profiles, CancellationToken ct) =>
            profiles.GetSlotsAsync(slug, service, location, from, to, ct));

        g.MapPost("/artists/{slug}/bookings", (string slug, PublicBookingRequest body, BookingService booking, CancellationToken ct) => booking.BookPublicAsync(slug, body, ct))
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);

        // Multipart: "data" (JSON IntakeRequest) + up to 5 "images".
        g.MapPost("/artists/{slug}/requests", async (string slug, HttpContext ctx, RequestService requests, StorageSettings storage, IOptions<JsonOptions> json, CancellationToken ct) =>
        {
            Uploads.AllowBody(ctx, (storage.MaxUploadBytes * MediaService.MaxReferenceImages) + (256 * 1024));
            if (!ctx.Request.HasFormContentType)
            {
                throw AppException.Validation("data", "Send the form as multipart/form-data.");
            }

            var form = await ctx.Request.ReadFormAsync(ct);
            IntakeRequest? data;
            try
            {
                data = JsonSerializer.Deserialize<IntakeRequest>(form["data"].ToString(), json.Value.SerializerOptions);
            }
            catch (JsonException)
            {
                data = null;
            }

            if (data is null)
            {
                throw AppException.Validation("data", "The form data is missing or malformed.");
            }

            var files = form.Files.GetFiles("images");
            if (files.Count > MediaService.MaxReferenceImages)
            {
                throw AppException.Validation("images", $"Attach up to {MediaService.MaxReferenceImages} images.");
            }

            var images = new List<byte[]>();
            foreach (var file in files)
            {
                images.Add(await Uploads.ReadAsync(file, storage.MaxUploadBytes, ct));
            }

            return await requests.SubmitAsync(slug, data, images, ct);
        }).RequireRateLimiting(RateLimitPolicies.PublicWrite).DisableAntiforgery();

        g.MapGet("/portfolio/{id:guid}", async (Guid id, HttpContext ctx, MediaService media, CancellationToken ct) =>
        {
            var file = await media.GetPortfolioImageAsync(id, ct);
            ctx.Response.Headers.CacheControl = "public, max-age=86400, immutable";
            return Results.File(file.Content, file.ContentType);
        });
    }
}

public static class ClientEndpoints
{
    public static void MapClientEndpoints(this IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/client/{token}");

        g.MapGet("/", (string token, ClientPortalService portal, CancellationToken ct) => portal.GetAsync(token, ct));

        g.MapPost("/requests/{id:guid}/messages", (string token, Guid id, MessageRequest body, ClientPortalService portal, CancellationToken ct) =>
            portal.MessageAsync(token, id, body.Body, ct)).RequireRateLimiting(RateLimitPolicies.PublicWrite);

        g.MapPost("/quotes/{id:guid}/accept", (string token, Guid id, ClientPortalService portal, CancellationToken ct) => portal.DecideQuoteAsync(token, id, true, ct));

        g.MapPost("/quotes/{id:guid}/reject", (string token, Guid id, ClientPortalService portal, CancellationToken ct) => portal.DecideQuoteAsync(token, id, false, ct));

        g.MapPost("/appointments/{id:guid}/cancel", async (string token, Guid id, ReasonRequest body, ClientPortalService portal, CancellationToken ct) =>
        {
            await portal.CancelAppointmentAsync(token, id, body.Reason, ct);
            return Results.NoContent();
        });

        g.MapGet("/images/{id:guid}", async (string token, Guid id, HttpContext ctx, ClientPortalService portal, CancellationToken ct) =>
        {
            var file = await portal.GetImageAsync(token, id, ct);
            ctx.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.File(file.Content, file.ContentType);
        });
    }
}

public static class ArtistEndpoints
{
    public static void MapArtistEndpoints(this IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/artist").RequireSignedIn();

        // Profile & look
        g.MapPost("/profile", (CreateProfileRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.CreateProfileAsync(ctx.UserId(), body, ct));
        g.MapGet("/profile", (HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.GetProfileAsync(ctx.UserId(), ct));
        g.MapPut("/profile", (UpdateProfileRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.UpdateProfileAsync(ctx.UserId(), body, ct));
        g.MapGet("/themes", () => Themes.Keys);
        g.MapPut("/css/draft", (CssRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.SaveCssDraftAsync(ctx.UserId(), body.Css, ct));
        g.MapPost("/css/publish", (HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.PublishCssAsync(ctx.UserId(), ct));

        // Locations, hours & trips, services
        g.MapGet("/locations", (HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.ListLocationsAsync(ctx.UserId(), ct));
        g.MapPost("/locations", (LocationRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.SaveLocationAsync(ctx.UserId(), null, body, ct));
        g.MapPut("/locations/{id:guid}", (Guid id, LocationRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.SaveLocationAsync(ctx.UserId(), id, body, ct));
        g.MapDelete("/locations/{id:guid}", async (Guid id, HttpContext ctx, ArtistService artists, CancellationToken ct) =>
        {
            await artists.DeleteLocationAsync(ctx.UserId(), id, ct);
            return Results.NoContent();
        });
        g.MapGet("/availability", (HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.ListRulesAsync(ctx.UserId(), ct));
        g.MapPut("/availability", (List<RuleDto> body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.ReplaceRulesAsync(ctx.UserId(), body, ct));
        g.MapGet("/services", (HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.ListServicesAsync(ctx.UserId(), ct));
        g.MapPost("/services", (ServiceRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.SaveServiceAsync(ctx.UserId(), null, body, ct));
        g.MapPut("/services/{id:guid}", (Guid id, ServiceRequest body, HttpContext ctx, ArtistService artists, CancellationToken ct) => artists.SaveServiceAsync(ctx.UserId(), id, body, ct));
        g.MapDelete("/services/{id:guid}", async (Guid id, HttpContext ctx, ArtistService artists, CancellationToken ct) =>
        {
            await artists.DeleteServiceAsync(ctx.UserId(), id, ct);
            return Results.NoContent();
        });

        // Agenda
        g.MapGet("/agenda", (DateTimeOffset from, DateTimeOffset to, bool? includeInactive, HttpContext ctx, CalendarService calendar, CancellationToken ct) =>
            calendar.GetAgendaAsync(ctx.UserId(), from, to, includeInactive ?? false, ct));
        g.MapGet("/slots", async (Guid service, Guid? location, DateOnly from, DateOnly to, HttpContext ctx, ArtistService artists, PublicProfileService profiles, CancellationToken ct) =>
        {
            var profile = await artists.GetProfileAsync(ctx.UserId(), ct);
            return await profiles.GetSlotsAsync(profile.Slug, service, location, from, to, ct);
        });
        g.MapPost("/blocks", (BlockRequest body, HttpContext ctx, CalendarService calendar, CancellationToken ct) => calendar.CreateBlockAsync(ctx.UserId(), body, ct));
        g.MapDelete("/blocks/{id:guid}", async (Guid id, HttpContext ctx, CalendarService calendar, CancellationToken ct) =>
        {
            await calendar.DeleteBlockAsync(ctx.UserId(), id, ct);
            return Results.NoContent();
        });
        g.MapPost("/appointments", (ArtistBookingRequest body, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.CreateByArtistAsync(ctx.UserId(), body, ct));
        g.MapPost("/appointments/{id:guid}/confirm", (Guid id, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.ConfirmAsync(ctx.UserId(), id, ct));
        g.MapPost("/appointments/{id:guid}/cancel", (Guid id, CancelRequest body, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.CancelAsync(ctx.UserId(), id, body, ct));
        g.MapPost("/appointments/{id:guid}/reschedule", (Guid id, RescheduleRequest body, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.RescheduleAsync(ctx.UserId(), id, body, ct));
        g.MapPost("/appointments/{id:guid}/complete", (Guid id, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.MarkAsync(ctx.UserId(), id, AppointmentStatus.Completed, ct));
        g.MapPost("/appointments/{id:guid}/no-show", (Guid id, HttpContext ctx, BookingService booking, CancellationToken ct) => booking.MarkAsync(ctx.UserId(), id, AppointmentStatus.NoShow, ct));

        // Google Calendar & other iCal feeds
        g.MapGet("/ical", (HttpContext ctx, IcalService ical, CancellationToken ct) => ical.ListAsync(ctx.UserId(), ct));
        g.MapPost("/ical", (AddFeedRequest body, HttpContext ctx, IcalService ical, CancellationToken ct) => ical.AddUrlFeedAsync(ctx.UserId(), body, ct));
        g.MapPost("/ical/import", async (HttpContext ctx, IcalService ical, IcalSettings settings, CancellationToken ct) =>
        {
            Uploads.AllowBody(ctx, settings.MaxBytes + (64 * 1024));
            var form = await ctx.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? throw AppException.Validation("file", "Choose an .ics file.");
            if (file.Length > settings.MaxBytes)
            {
                throw AppException.Validation("file", "The calendar file is too large.");
            }

            await using var stream = file.OpenReadStream();
            return await ical.ImportFileAsync(ctx.UserId(), form["name"].ToString(), stream, ct);
        }).RequireRateLimiting(RateLimitPolicies.Upload).DisableAntiforgery();
        g.MapPost("/ical/{id:guid}/refresh", (Guid id, HttpContext ctx, IcalService ical, CancellationToken ct) => ical.RefreshAsync(ctx.UserId(), id, ct));
        g.MapDelete("/ical/{id:guid}", async (Guid id, HttpContext ctx, IcalService ical, CancellationToken ct) =>
        {
            await ical.DeleteAsync(ctx.UserId(), id, ct);
            return Results.NoContent();
        });

        // Portfolio
        g.MapGet("/portfolio", async (HttpContext ctx, ArtistService artists, MediaService media, CancellationToken ct) =>
            await media.ListPortfolioAsync((await artists.GetProfileAsync(ctx.UserId(), ct)).Id, ct));
        g.MapPost("/portfolio", async (HttpContext ctx, MediaService media, StorageSettings storage, CancellationToken ct) =>
        {
            Uploads.AllowBody(ctx, storage.MaxUploadBytes + (64 * 1024));
            var form = await ctx.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("image") ?? throw AppException.Validation("image", "Choose an image.");
            var bytes = await Uploads.ReadAsync(file, storage.MaxUploadBytes, ct);
            return await media.UploadPortfolioAsync(ctx.UserId(), bytes, form["caption"].ToString(), ct);
        }).RequireRateLimiting(RateLimitPolicies.Upload).DisableAntiforgery();
        g.MapPut("/portfolio/{id:guid}", async (Guid id, PortfolioUpdate body, HttpContext ctx, MediaService media, CancellationToken ct) =>
        {
            await media.UpdatePortfolioAsync(ctx.UserId(), id, body, ct);
            return Results.NoContent();
        });
        g.MapDelete("/portfolio/{id:guid}", async (Guid id, HttpContext ctx, MediaService media, CancellationToken ct) =>
        {
            await media.DeletePortfolioAsync(ctx.UserId(), id, ct);
            return Results.NoContent();
        });

        // Requests (swipe / inbox / pipeline)
        g.MapGet("/requests", (bool? includeDeclined, HttpContext ctx, RequestService requests, CancellationToken ct) => requests.ListAsync(ctx.UserId(), includeDeclined ?? false, ct));
        g.MapGet("/requests/{id:guid}", (Guid id, HttpContext ctx, RequestService requests, CancellationToken ct) => requests.GetAsync(ctx.UserId(), id, ct));
        g.MapPost("/requests/{id:guid}/triage", (Guid id, TriageCommand body, HttpContext ctx, RequestService requests, CancellationToken ct) => requests.TriageAsync(ctx.UserId(), id, body, ct));
        g.MapPost("/requests/{id:guid}/undo", (Guid id, HttpContext ctx, RequestService requests, CancellationToken ct) => requests.UndoAsync(ctx.UserId(), id, ct));
        g.MapPost("/requests/{id:guid}/messages", (Guid id, MessageRequest body, HttpContext ctx, RequestService requests, CancellationToken ct) => requests.ArtistMessageAsync(ctx.UserId(), id, body.Body, ct));
        g.MapPost("/requests/{id:guid}/project", (Guid id, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.OpenForRequestAsync(ctx.UserId(), id, ct));

        // Projects: quote → deposit → sessions
        var p = g.MapGroup("/projects/{id:guid}");
        p.MapGet("/", (Guid id, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.GetForUserAsync(ctx.UserId(), id, ct));
        p.MapPut("/quote", (Guid id, QuoteDraftRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.SaveDraftAsync(ctx.UserId(), id, body, ct));
        p.MapPost("/quote/send", (Guid id, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.SendQuoteAsync(ctx.UserId(), id, ct));
        p.MapPost("/deposits", (Guid id, DepositRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.RecordDepositAsync(ctx.UserId(), id, body, ct));
        p.MapPost("/deposits/{depositId:guid}/reconcile", (Guid id, Guid depositId, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.ReconcileDepositAsync(ctx.UserId(), id, depositId, ct));
        p.MapPost("/deposits/{depositId:guid}/void", (Guid id, Guid depositId, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.VoidDepositAsync(ctx.UserId(), id, depositId, ct));
        p.MapPost("/sessions", (Guid id, SessionRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.AddSessionAsync(ctx.UserId(), id, body, ct));
        p.MapPut("/sessions/{sessionId:guid}", (Guid id, Guid sessionId, SessionRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.UpdateSessionAsync(ctx.UserId(), id, sessionId, body, ct));
        p.MapDelete("/sessions/{sessionId:guid}", (Guid id, Guid sessionId, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.DeleteSessionAsync(ctx.UserId(), id, sessionId, ct));
        p.MapPost("/schedule", (Guid id, ScheduleSessionsRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.ScheduleAsync(ctx.UserId(), id, body, ct));
        p.MapPost("/cancel", (Guid id, CancelProjectRequest body, HttpContext ctx, ProjectService projects, CancellationToken ct) => projects.CancelAsync(ctx.UserId(), id, body.NotifyClient, ct));

        // Private reference images (owner only)
        api.MapGet("/media/requests/{id:guid}", async (Guid id, HttpContext ctx, ArtistService artists, MediaService media, CancellationToken ct) =>
        {
            var profile = await artists.GetProfileAsync(ctx.UserId(), ct);
            var file = await media.GetReferenceImageAsync(id, profile.Id, null, ct);
            ctx.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.File(file.Content, file.ContentType);
        }).RequireSignedIn();
    }
}
