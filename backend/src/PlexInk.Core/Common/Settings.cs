using Microsoft.Extensions.Configuration;

namespace PlexInk.Core.Common;

public sealed class AppSettings
{
    public string BrandName { get; set; } = "PlexInk";

    public string PublicFrontendUrl { get; set; } = "http://localhost:5174";

    public IReadOnlyList<string> AllowedOrigins { get; set; } = [];

    public bool IsDevelopment { get; set; }

    /// <summary>Development-only sign-in without email (also requires the Development environment).</summary>
    public bool DevSignIn { get; set; }

    public bool MigrateOnStartup { get; set; }

    public bool OpenApiEnabled { get; set; }

    public string FrontendUrl(string pathAndQuery) => PublicFrontendUrl.TrimEnd('/') + pathAndQuery;
}

public sealed class AuthSettings
{
    public string TokenSigningKey { get; set; } = string.Empty;

    public bool SecureCookies { get; set; } = true;

    public int LoginTokenMinutes { get; set; } = 15;

    public int SessionDays { get; set; } = 30;

    public int MaxSignInEmailsPerHour { get; set; } = 5;

    public int MaxCodeAttempts { get; set; } = 5;

    public int ClientLinkDays { get; set; } = 90;
}

public sealed class DatabaseSettings
{
    public string ConnectionString { get; set; } = string.Empty;
}

public sealed class StorageSettings
{
    /// <summary><c>filesystem</c> or <c>s3</c>.</summary>
    public string Provider { get; set; } = "filesystem";

    public string LocalPath { get; set; } = ".data/storage";

    public string? Endpoint { get; set; }

    public string? Region { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string PortfolioBucket { get; set; } = "plexink-portfolio";

    public string PrivateBucket { get; set; } = "plexink-private";

    public long MaxUploadBytes { get; set; } = 8 * 1024 * 1024;
}

public sealed class EmailSettings
{
    /// <summary><c>smtp</c> or <c>log</c>.</summary>
    public string Provider { get; set; } = "log";

    public string From { get; set; } = "PlexInk <no-reply@plexink.local>";

    public string? SmtpHost { get; set; }

    public int SmtpPort { get; set; } = 1025;

    public string? SmtpUsername { get; set; }

    public string? SmtpPassword { get; set; }

    public string SmtpSecurity { get; set; } = "auto";
}

public sealed class JobSettings
{
    public int LeaseSeconds { get; set; } = 120;

    public int MaxAttempts { get; set; } = 8;

    public int PollSeconds { get; set; } = 2;
}

public sealed class IcalSettings
{
    /// <summary>Tests only: allow fetching feeds from loopback/private addresses.</summary>
    public bool AllowPrivateNetworks { get; set; }

    public int MaxBytes { get; set; } = 5 * 1024 * 1024;

    public int RefreshHours { get; set; } = 6;
}

public sealed class ConfigurationValidationException(string message) : Exception(message);

public sealed record PlexInkSettings(
    AppSettings App,
    AuthSettings Auth,
    DatabaseSettings Database,
    StorageSettings Storage,
    EmailSettings Email,
    JobSettings Jobs,
    IcalSettings Ical);

/// <summary>Reads flat environment-style keys (see .env.example) and fails fast on invalid configuration.</summary>
public static class SettingsLoader
{
    public static PlexInkSettings Load(IConfiguration config, string environmentName)
    {
        string? Get(string key) => string.IsNullOrWhiteSpace(config[key]) ? null : config[key]!.Trim();
        bool Bool(string key, bool fallback) => Get(key) is { } v ? v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" : fallback;
        int Int(string key, int fallback) => int.TryParse(Get(key), out var v) ? v : fallback;

        var isDev = string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase);
        var errors = new List<string>();

        var frontend = Get("PUBLIC_FRONTEND_URL") ?? "http://localhost:5174";
        var origins = (Get("ALLOWED_ORIGINS") ?? frontend)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.TrimEnd('/'))
            .ToList();

        var app = new AppSettings
        {
            PublicFrontendUrl = frontend,
            AllowedOrigins = origins,
            IsDevelopment = isDev,
            DevSignIn = isDev && Bool("DEV_SIGN_IN", false),
            MigrateOnStartup = Bool("MIGRATE_ON_STARTUP", isDev),
            OpenApiEnabled = Bool("OPENAPI_ENABLED", isDev),
        };

        var auth = new AuthSettings
        {
            TokenSigningKey = Get("AUTH_TOKEN_SIGNING_KEY") ?? string.Empty,
            SecureCookies = Bool("SECURE_COOKIES", !isDev),
            SessionDays = Int("SESSION_DAYS", 30),
            MaxSignInEmailsPerHour = Int("MAX_SIGN_IN_EMAILS_PER_HOUR", 5),
        };
        if (auth.TokenSigningKey.Length < 32)
        {
            errors.Add("AUTH_TOKEN_SIGNING_KEY must be set to at least 32 characters (e.g. `openssl rand -base64 48`).");
        }

        var database = new DatabaseSettings { ConnectionString = Get("DATABASE_CONNECTION_STRING") ?? string.Empty };
        if (database.ConnectionString.Length == 0)
        {
            errors.Add("DATABASE_CONNECTION_STRING is required.");
        }

        var storage = new StorageSettings
        {
            Provider = (Get("STORAGE_PROVIDER") ?? "filesystem").ToLowerInvariant(),
            LocalPath = Get("STORAGE_LOCAL_PATH") ?? ".data/storage",
            Endpoint = Get("STORAGE_ENDPOINT"),
            Region = Get("STORAGE_REGION"),
            AccessKey = Get("STORAGE_ACCESS_KEY"),
            SecretKey = Get("STORAGE_SECRET_KEY"),
            PortfolioBucket = Get("STORAGE_PORTFOLIO_BUCKET") ?? "plexink-portfolio",
            PrivateBucket = Get("STORAGE_PRIVATE_BUCKET") ?? "plexink-private",
        };
        if (storage.Provider is not ("filesystem" or "s3"))
        {
            errors.Add("STORAGE_PROVIDER must be `filesystem` or `s3`.");
        }
        else if (storage.Provider == "s3" && (storage.AccessKey is null || storage.SecretKey is null))
        {
            errors.Add("STORAGE_ACCESS_KEY and STORAGE_SECRET_KEY are required when STORAGE_PROVIDER=s3.");
        }

        if (storage.PortfolioBucket == storage.PrivateBucket)
        {
            errors.Add("STORAGE_PORTFOLIO_BUCKET and STORAGE_PRIVATE_BUCKET must differ (private references never share the public bucket).");
        }

        var email = new EmailSettings
        {
            Provider = (Get("EMAIL_PROVIDER") ?? (Get("SMTP_HOST") is null ? "log" : "smtp")).ToLowerInvariant(),
            From = Get("EMAIL_FROM") ?? "PlexInk <no-reply@plexink.local>",
            SmtpHost = Get("SMTP_HOST"),
            SmtpPort = Int("SMTP_PORT", 1025),
            SmtpUsername = Get("SMTP_USERNAME"),
            SmtpPassword = Get("SMTP_PASSWORD"),
            SmtpSecurity = Get("SMTP_SECURITY") ?? "auto",
        };
        if (email.Provider is not ("smtp" or "log"))
        {
            errors.Add("EMAIL_PROVIDER must be `smtp` or `log`.");
        }
        else if (email.Provider == "smtp" && email.SmtpHost is null)
        {
            errors.Add("SMTP_HOST is required when EMAIL_PROVIDER=smtp.");
        }
        else if (email.Provider == "log" && !isDev)
        {
            errors.Add("EMAIL_PROVIDER=log is only allowed in Development; configure SMTP.");
        }

        var jobs = new JobSettings { PollSeconds = Int("JOB_POLL_SECONDS", 2) };
        var ical = new IcalSettings { AllowPrivateNetworks = Bool("ICAL_ALLOW_PRIVATE_NETWORKS", false) };

        if (!isDev && !auth.SecureCookies)
        {
            errors.Add("SECURE_COOKIES=false is only allowed in Development.");
        }

        if (errors.Count > 0)
        {
            throw new ConfigurationValidationException("Invalid configuration:\n - " + string.Join("\n - ", errors));
        }

        return new PlexInkSettings(app, auth, database, storage, email, jobs, ical);
    }
}
