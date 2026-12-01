using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Artists;
using PlexInk.Core.Auth;
using PlexInk.Core.Common;
using PlexInk.Core.Media;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Projects;
using PlexInk.Core.Requests;
using PlexInk.Core.Scheduling;
using PlexInk.Core.Security;

namespace PlexInk.Core;

public static class DependencyInjection
{
    /// <summary>Registers persistence, domain services, storage, email and job handlers (shared by the API and the worker).</summary>
    public static IServiceCollection AddPlexInkCore(this IServiceCollection services, PlexInkSettings settings)
    {
        services.AddSingleton(settings);
        services.AddSingleton(settings.App);
        services.AddSingleton(settings.Auth);
        services.AddSingleton(settings.Database);
        services.AddSingleton(settings.Storage);
        services.AddSingleton(settings.Email);
        services.AddSingleton(settings.Jobs);
        services.AddSingleton(settings.Ical);
        services.AddSingleton(TimeProvider.System);

        services.AddDbContext<PlexInkDbContext>(options => ConfigureDb(options, settings.Database.ConnectionString));

        services.AddSingleton<TokenProtector>();
        services.AddSingleton<EmailComposer>();
        services.AddSingleton<SafeFeedFetcher>();
        if (settings.Storage.Provider == "s3")
        {
            services.AddSingleton<IObjectStorage, S3ObjectStorage>();
        }
        else
        {
            services.AddSingleton<IObjectStorage, FileSystemObjectStorage>();
        }

        if (settings.Email.Provider == "smtp")
        {
            services.AddSingleton<IEmailService, SmtpEmailService>();
        }
        else
        {
            services.AddSingleton<IEmailService, LoggingEmailService>();
        }

        services.AddScoped<JobQueue>();
        services.AddScoped<JobRunner>();
        services.AddScoped<IJobHandler, SendEmailJobHandler>();
        services.AddScoped<IJobHandler, DeclineNoticeJobHandler>();
        services.AddScoped<IJobHandler, ReminderJobHandler>();
        services.AddScoped<NotificationComposer>();

        services.AddScoped<AuthService>();
        services.AddScoped<ClientLinks>();
        services.AddScoped<ArtistService>();
        services.AddScoped<PublicProfileService>();
        services.AddScoped<MediaService>();
        services.AddScoped<AvailabilityService>();
        services.AddScoped<BookingService>();
        services.AddScoped<CalendarService>();
        services.AddScoped<IcalService>();
        services.AddScoped<RequestService>();
        services.AddScoped<ProjectService>();
        services.AddScoped<ClientPortalService>();
        return services;
    }

    public static void ConfigureDb(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(PlexInkDbContext).Assembly.FullName))
            .UseSnakeCaseNamingConvention();

    public static async Task MigrateDatabaseAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlexInkDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Migrations");
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        if (pending.Count == 0)
        {
            logger.LogInformation("Database schema is up to date");
            return;
        }

        logger.LogInformation("Applying {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
        await db.Database.MigrateAsync(cancellationToken);
    }
}

/// <summary>Lets `dotnet ef migrations add` create the context without starting the app.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PlexInkDbContext>
{
    public PlexInkDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<PlexInkDbContext>();
        DependencyInjection.ConfigureDb(
            builder,
            Environment.GetEnvironmentVariable("DATABASE_CONNECTION_STRING") ?? "Host=localhost;Port=5433;Database=plexink;Username=plexink;Password=design-time");
        return new PlexInkDbContext(builder.Options);
    }
}
