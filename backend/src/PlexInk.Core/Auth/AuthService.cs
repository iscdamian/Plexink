using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;
using PlexInk.Core.Notifications;
using PlexInk.Core.Persistence;
using PlexInk.Core.Security;

namespace PlexInk.Core.Auth;

public sealed record MagicLinkRequest(string? Email, Language? Language, string? ReturnPath);

public sealed record MagicLinkResponse(bool Sent, int CodeLength, int ExpiresInMinutes);

public sealed record VerifyRequest(string? Token, string? Email, string? Code);

public sealed record DevSignInRequest(string? Email, Language? Language);

public sealed record ArtistSummary(Guid Id, string Slug, string DisplayName);

public sealed record MeResponse(Guid Id, string Email, Language PreferredLanguage, ArtistSummary? Artist, DateTimeOffset CreatedAt);

public sealed record VerifyResponse(MeResponse User, string? ReturnPath);

public sealed record SignInResult(VerifyResponse Response, string SessionToken, DateTimeOffset ExpiresAt);

public sealed record SessionPrincipal(Guid SessionId, Guid UserId, string Email, DateTimeOffset ExpiresAt, bool Refreshed);

/// <summary>Passwordless sign-in for artists: an emailed magic link plus a 6-digit code (for when the link opens in another browser).</summary>
public sealed class AuthService(
    PlexInkDbContext db,
    TokenProtector protector,
    IEmailService email,
    EmailComposer composer,
    AppSettings appSettings,
    AuthSettings settings,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    public const int CodeLength = 6;
    private static readonly TimeSpan SessionTouchInterval = TimeSpan.FromHours(1);

    public async Task<MagicLinkResponse> RequestMagicLinkAsync(MagicLinkRequest request, CancellationToken cancellationToken)
    {
        if (!EmailAddress.IsValid(request.Email))
        {
            throw AppException.Validation("email", "Enter a valid email address.");
        }

        var normalized = EmailAddress.Normalize(request.Email!);
        var language = request.Language ?? Language.En;
        var now = clock.GetUtcNow();
        var response = new MagicLinkResponse(true, CodeLength, settings.LoginTokenMinutes);

        var recent = await db.LoginTokens.CountAsync(t => t.Email == normalized && t.CreatedAt > now.AddHours(-1), cancellationToken);
        if (recent >= settings.MaxSignInEmailsPerHour)
        {
            throw new AppException(ErrorCodes.RateLimited, 429, "Too many sign-in emails", "Please wait a while before requesting another sign-in email.")
            {
                RetryAfter = TimeSpan.FromMinutes(15),
            };
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == normalized, cancellationToken);
        if (user is { DisabledAt: not null })
        {
            logger.LogInformation("Sign-in requested for a disabled account; no email sent.");
            return response;
        }

        await db.LoginTokens.Where(t => t.Email == normalized && t.ConsumedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), cancellationToken);

        var token = TokenProtector.CreateToken();
        var code = TokenProtector.CreateNumericCode(CodeLength);
        db.LoginTokens.Add(new LoginToken
        {
            Email = normalized,
            TokenHash = protector.Hash(HashPurposes.LoginToken, token),
            CodeHash = protector.Hash(HashPurposes.LoginCode, normalized + ":" + code),
            ReturnPath = EmailAddress.SafeReturnPath(request.ReturnPath),
            Language = language,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(settings.LoginTokenMinutes),
        });
        await db.SaveChangesAsync(cancellationToken);

        var link = appSettings.FrontendUrl("/auth/verify?token=" + Uri.EscapeDataString(token));
        try
        {
            await email.SendAsync(composer.SignIn(normalized, language, link, code, settings.LoginTokenMinutes), cancellationToken);
        }
        catch (EmailDeliveryException ex)
        {
            logger.LogError(ex, "Failed to send sign-in email.");
            throw new AppException(ErrorCodes.EmailDeliveryFailed, 503, "We couldn't send the email", "Please try again in a few minutes.");
        }

        return response;
    }

    public async Task<SignInResult> VerifyAsync(VerifyRequest request, string? userAgent, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        LoginToken? login;

        if (!string.IsNullOrWhiteSpace(request.Token))
        {
            var hash = protector.Hash(HashPurposes.LoginToken, request.Token.Trim());
            login = await db.LoginTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
            if (login is null || login.ConsumedAt is not null || login.ExpiresAt <= now)
            {
                throw InvalidToken();
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.Email) && !string.IsNullOrWhiteSpace(request.Code))
        {
            var normalized = EmailAddress.Normalize(request.Email);
            login = await db.LoginTokens
                .Where(t => t.Email == normalized && t.ConsumedAt == null && t.ExpiresAt > now)
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (login is null)
            {
                throw InvalidToken();
            }

            if (login.FailedAttempts >= settings.MaxCodeAttempts)
            {
                throw TooManyAttempts();
            }

            var expected = protector.Hash(HashPurposes.LoginCode, normalized + ":" + request.Code.Trim());
            if (!TokenProtector.FixedTimeEquals(expected, login.CodeHash))
            {
                login.FailedAttempts++;
                if (login.FailedAttempts >= settings.MaxCodeAttempts)
                {
                    login.ConsumedAt = now;
                    await db.SaveChangesAsync(cancellationToken);
                    throw TooManyAttempts();
                }

                await db.SaveChangesAsync(cancellationToken);
                throw InvalidToken();
            }
        }
        else
        {
            throw AppException.Validation("token", "Provide the link token or your email and code.");
        }

        // Single use even under concurrent verification of the same token.
        var consumed = await db.LoginTokens.Where(t => t.Id == login.Id && t.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now), cancellationToken);
        if (consumed == 0)
        {
            throw InvalidToken();
        }

        var user = await FindOrCreateUserAsync(login.Email, login.Language, now, cancellationToken);
        if (user.DisabledAt is not null)
        {
            throw AccountDisabled();
        }

        var (session, sessionToken) = StartSession(user, userAgent, now);
        await db.SaveChangesAsync(cancellationToken);

        var me = await GetMeAsync(user.Id, cancellationToken);
        return new SignInResult(new VerifyResponse(me, login.ReturnPath), sessionToken, session.ExpiresAt);
    }

    /// <summary>Local development only (DEV_SIGN_IN in Development): signs in without the email round trip.</summary>
    public async Task<SignInResult> DevSignInAsync(DevSignInRequest request, string? userAgent, CancellationToken cancellationToken)
    {
        if (!appSettings.DevSignIn || !appSettings.IsDevelopment)
        {
            throw new AppException(ErrorCodes.DevSignInDisabled, 404, "Not found");
        }

        if (!EmailAddress.IsValid(request.Email))
        {
            throw AppException.Validation("email", "Enter a valid email address.");
        }

        var now = clock.GetUtcNow();
        var user = await FindOrCreateUserAsync(EmailAddress.Normalize(request.Email!), request.Language ?? Language.En, now, cancellationToken);
        if (user.DisabledAt is not null)
        {
            throw AccountDisabled();
        }

        var (session, sessionToken) = StartSession(user, userAgent, now);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogWarning("DEV sign-in (email verification skipped) for user {UserId}.", user.Id);
        return new SignInResult(new VerifyResponse(await GetMeAsync(user.Id, cancellationToken), null), sessionToken, session.ExpiresAt);
    }

    private async Task<User> FindOrCreateUserAsync(string normalizedEmail, Language language, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);
        if (user is not null)
        {
            return user;
        }

        user = new User { Email = normalizedEmail, PreferredLanguage = language, CreatedAt = now, UpdatedAt = now };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return user;
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.Entry(user).State = EntityState.Detached;
            return await db.Users.FirstAsync(u => u.Email == normalizedEmail, cancellationToken);
        }
    }

    private (UserSession Session, string Token) StartSession(User user, string? userAgent, DateTimeOffset now)
    {
        user.LastLoginAt = now;
        user.UpdatedAt = now;
        var sessionToken = TokenProtector.CreateToken();
        var session = new UserSession
        {
            UserId = user.Id,
            TokenHash = protector.Hash(HashPurposes.Session, sessionToken),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddDays(settings.SessionDays),
            UserAgent = userAgent is { Length: > 300 } ? userAgent[..300] : userAgent,
        };
        db.UserSessions.Add(session);
        return (session, sessionToken);
    }

    /// <summary>Resolves a session cookie; slides the expiry at most once per hour.</summary>
    public async Task<SessionPrincipal?> AuthenticateAsync(string rawToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length > 200)
        {
            return null;
        }

        var hash = protector.Hash(HashPurposes.Session, rawToken);
        var now = clock.GetUtcNow();
        var session = await db.UserSessions.Include(s => s.User).FirstOrDefaultAsync(s => s.TokenHash == hash, cancellationToken);
        if (session?.User is null || session.RevokedAt is not null || session.ExpiresAt <= now || session.User.DisabledAt is not null)
        {
            return null;
        }

        var refreshed = false;
        if (now - session.LastSeenAt >= SessionTouchInterval)
        {
            session.LastSeenAt = now;
            session.ExpiresAt = now.AddDays(settings.SessionDays);
            await db.SaveChangesAsync(cancellationToken);
            refreshed = true;
        }

        return new SessionPrincipal(session.Id, session.UserId, session.User.Email, session.ExpiresAt, refreshed);
    }

    public async Task LogoutAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), cancellationToken);
    }

    public async Task<MeResponse> GetMeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new AppException(ErrorCodes.Unauthenticated, 401, "Please sign in");
        var artist = await db.Artists.AsNoTracking().Where(a => a.UserId == userId)
            .Select(a => new ArtistSummary(a.Id, a.Slug, a.DisplayName)).FirstOrDefaultAsync(cancellationToken);
        return new MeResponse(user.Id, user.Email, user.PreferredLanguage, artist, user.CreatedAt);
    }

    private static AppException InvalidToken() =>
        new(ErrorCodes.InvalidOrExpiredToken, 400, "This sign-in link or code is invalid or has expired", "Please request a new sign-in email.");

    private static AppException TooManyAttempts() =>
        new(ErrorCodes.TooManyAttempts, 429, "Too many attempts", "Please request a new sign-in email.");

    private static AppException AccountDisabled() =>
        new(ErrorCodes.AccountDisabled, 403, "This account is disabled", "Please contact support.");
}
