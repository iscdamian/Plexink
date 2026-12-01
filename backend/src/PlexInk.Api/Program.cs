using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PlexInk.Api.Cli;
using PlexInk.Api.Endpoints;
using PlexInk.Api.Http;
using PlexInk.Core;
using PlexInk.Core.Common;
using PlexInk.Core.Persistence;
using Serilog;
using Serilog.Formatting.Compact;

if (CliCommands.IsCommand(args))
{
    try
    {
        return await CliCommands.RunAsync(args);
    }
    catch (ConfigurationValidationException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);

PlexInkSettings settings;
try
{
    settings = SettingsLoader.Load(builder.Configuration, builder.Environment.EnvironmentName);
}
catch (ConfigurationValidationException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

builder.Services.AddSerilog((_, config) =>
{
    config.ReadFrom.Configuration(builder.Configuration).Enrich.FromLogContext().Enrich.WithProperty("Service", "api");
    if (builder.Environment.IsDevelopment())
    {
        config.WriteTo.Console();
    }
    else
    {
        config.WriteTo.Console(new RenderedCompactJsonFormatter());
    }
});

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 1024 * 1024;
});

builder.Services.AddPlexInkCore(settings);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Services.AddPlexInkRateLimiting();
builder.Services.AddOpenApi();
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Only the reverse proxy sits in front of the API (private Docker network), so trust one hop.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

if (settings.App.MigrateOnStartup)
{
    await DependencyInjection.MigrateDatabaseAsync(app.Services);
}

if (settings.App.DevSignIn)
{
    app.Logger.LogWarning("DEV_SIGN_IN is ON: anyone can sign in without email. Development only.");
}

app.UseForwardedHeaders();
app.UseSerilogRequestLogging(o =>
{
    // Never log query strings or client-link tokens in paths.
    o.MessageTemplate = "HTTP {RequestMethod} {RequestPathSafe} responded {StatusCode} in {Elapsed:0} ms";
    o.EnrichDiagnosticContext = (diag, ctx) => diag.Set("RequestPathSafe", ctx.Request.Path.StartsWithSegments("/api/client") ? "/api/client/***" : ctx.Request.Path.ToString());
    o.GetLevel = (ctx, _, ex) => ex is not null || ctx.Response.StatusCode >= 500
        ? Serilog.Events.LogEventLevel.Error
        : ctx.Request.Path.StartsWithSegments("/health")
            ? Serilog.Events.LogEventLevel.Verbose
            : Serilog.Events.LogEventLevel.Information;
});
app.UseMiddleware<ExceptionMappingMiddleware>();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/api/public/portfolio"))
    {
        ctx.Response.Headers.CacheControl = "no-store";
    }

    await next(ctx);
});
app.UseRateLimiter();
app.UseMiddleware<CsrfMiddleware>();
app.UseMiddleware<SessionAuthenticationMiddleware>();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
if (settings.App.OpenApiEnabled)
{
    app.MapOpenApi();
}

var api = app.MapGroup("/api");
api.MapAuthEndpoints();
api.MapPublicEndpoints();
api.MapClientEndpoints();
api.MapArtistEndpoints();
app.MapFallback("/api/{**rest}", () => { throw AppException.NotFound("Endpoint"); });

await app.RunAsync();
return 0;

internal sealed class DatabaseHealthCheck(PlexInkDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Database unreachable");
}

/// <summary>Exposed for WebApplicationFactory integration tests.</summary>
public partial class Program;
