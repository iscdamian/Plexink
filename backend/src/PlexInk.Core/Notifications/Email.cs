using System.Net;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;
using PlexInk.Core.Common;
using PlexInk.Core.Domain;

namespace PlexInk.Core.Notifications;

public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody, string? ReplyTo = null);

public sealed class EmailDeliveryException(string message) : Exception(message);

public interface IEmailService
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Sends through any SMTP relay (Postmark, SES, Mailgun; Mailpit in development).</summary>
public sealed class SmtpEmailService(EmailSettings settings, ILogger<SmtpEmailService> logger) : IEmailService
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(settings.From));
        mime.To.Add(MailboxAddress.Parse(message.To));
        if (!string.IsNullOrWhiteSpace(message.ReplyTo))
        {
            mime.ReplyTo.Add(MailboxAddress.Parse(message.ReplyTo));
        }

        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

        var security = settings.SmtpSecurity.ToLowerInvariant() switch
        {
            "none" => SecureSocketOptions.None,
            "starttls" => SecureSocketOptions.StartTls,
            "ssl" => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.Auto,
        };

        using var client = new SmtpClient { Timeout = 30_000 };
        try
        {
            await client.ConnectAsync(settings.SmtpHost ?? "localhost", settings.SmtpPort, security, cancellationToken);
            if (!string.IsNullOrEmpty(settings.SmtpUsername))
            {
                await client.AuthenticateAsync(settings.SmtpUsername, settings.SmtpPassword ?? string.Empty, cancellationToken);
            }

            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            logger.LogInformation("SMTP email submitted.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new EmailDeliveryException("SMTP delivery failed: " + ex.GetType().Name);
        }
    }
}

/// <summary>Development-only fallback (rejected outside Development by the settings loader). Logs the plain-text body so links can be followed locally.</summary>
public sealed class LoggingEmailService(ILogger<LoggingEmailService> logger) : IEmailService
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogWarning("DEV EMAIL to {To}: {Subject}\n{Body}", message.To, message.Subject, message.TextBody);
        return Task.CompletedTask;
    }
}

/// <summary>Collects messages in memory (tests).</summary>
public sealed class InMemoryEmailService : IEmailService
{
    private readonly List<EmailMessage> _sent = [];

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        lock (_sent)
        {
            _sent.Add(message);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A minimal, accessible transactional email: heading, paragraphs and one call to action.</summary>
public sealed record EmailContent(string Subject, string Heading, IReadOnlyList<string> Lines, string? ActionLabel = null, string? ActionUrl = null, string? Footer = null);

public sealed class EmailComposer(AppSettings app)
{
    public static string T(Language lang, string en, string es) => lang == Language.Es ? es : en;

    public EmailMessage Render(string to, Language lang, EmailContent content, string? replyTo = null)
    {
        var footer = content.Footer ?? T(lang, $"Sent by {app.BrandName} on behalf of your artist.", $"Enviado por {app.BrandName} en nombre de tu artista.");
        var text = new StringBuilder();
        text.AppendLine(content.Heading).AppendLine();
        foreach (var line in content.Lines)
        {
            text.AppendLine(line).AppendLine();
        }

        if (content.ActionUrl is not null)
        {
            text.AppendLine($"{content.ActionLabel}: {content.ActionUrl}").AppendLine();
        }

        text.AppendLine("—").AppendLine(footer);

        var html = new StringBuilder();
        html.Append("<!doctype html><html><body style=\"margin:0;padding:24px;background:#f4f4f5;font-family:system-ui,-apple-system,Segoe UI,Roboto,sans-serif;color:#18181b\">");
        html.Append("<div style=\"max-width:520px;margin:0 auto;background:#fff;border-radius:12px;padding:28px\">");
        html.Append("<p style=\"font-weight:700;letter-spacing:.08em;font-size:12px;color:#71717a;margin:0 0 16px\">").Append(E(app.BrandName.ToUpperInvariant())).Append("</p>");
        html.Append("<h1 style=\"font-size:20px;margin:0 0 16px\">").Append(E(content.Heading)).Append("</h1>");
        foreach (var line in content.Lines)
        {
            html.Append("<p style=\"font-size:15px;line-height:1.5;margin:0 0 12px;white-space:pre-line\">").Append(E(line)).Append("</p>");
        }

        if (content.ActionUrl is not null)
        {
            html.Append("<p style=\"margin:24px 0\"><a href=\"").Append(E(content.ActionUrl))
                .Append("\" style=\"display:inline-block;background:#18181b;color:#fff;text-decoration:none;padding:12px 20px;border-radius:8px;font-weight:600\">")
                .Append(E(content.ActionLabel ?? "Open")).Append("</a></p>");
        }

        html.Append("<p style=\"font-size:12px;color:#71717a;margin:24px 0 0\">").Append(E(footer)).Append("</p></div></body></html>");
        return new EmailMessage(to, content.Subject, html.ToString(), text.ToString(), replyTo);
    }

    public EmailMessage SignIn(string to, Language lang, string link, string code, int minutes) => Render(to, lang, new EmailContent(
        T(lang, $"Your {app.BrandName} sign-in code: {code}", $"Tu código de acceso a {app.BrandName}: {code}"),
        T(lang, "Sign in to PlexInk", "Inicia sesión en PlexInk"),
        [
            T(lang, $"Your code is {code}. It expires in {minutes} minutes.", $"Tu código es {code}. Vence en {minutes} minutos."),
            T(lang, "If you didn't ask for this, you can ignore this email.", "Si no lo solicitaste, puedes ignorar este correo."),
        ],
        T(lang, "Sign in", "Iniciar sesión"),
        link,
        T(lang, $"{app.BrandName} — booking for independent tattoo artists.", $"{app.BrandName} — reservas para tatuadores independientes.")));

    private static string E(string value) => WebUtility.HtmlEncode(value);
}
