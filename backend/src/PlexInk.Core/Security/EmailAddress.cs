using System.Net.Mail;

namespace PlexInk.Core.Security;

public static class EmailAddress
{
    public const int MaxLength = 254;

    public static string Normalize(string email) => email.Trim().ToLowerInvariant();

    public static bool IsValid(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > MaxLength)
        {
            return false;
        }

        var trimmed = email.Trim();
        if (trimmed.Contains(' ', StringComparison.Ordinal) || trimmed.Count(c => c == '@') != 1)
        {
            return false;
        }

        try
        {
            var parsed = new MailAddress(trimmed);
            var domain = parsed.Host;
            return parsed.Address == trimmed && domain.Contains('.', StringComparison.Ordinal) && !domain.EndsWith('.');
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Returns a safe relative return path ("/..." but not "//..."), otherwise null.</summary>
    public static string? SafeReturnPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 500)
        {
            return null;
        }

        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith("/\\", StringComparison.Ordinal))
        {
            return null;
        }

        return path.Any(char.IsControl) ? null : path;
    }
}
