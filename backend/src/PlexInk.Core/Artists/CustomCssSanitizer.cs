using System.Text.RegularExpressions;
using PlexInk.Core.Common;

namespace PlexInk.Core.Artists;

/// <summary>
/// Validates artist custom CSS. It is only ever rendered nested inside <c>.pi-portfolio { … }</c> on the public portfolio page
/// (never on booking, intake or client pages), and may not load external resources or escape its style element.
/// </summary>
public static partial class CustomCssSanitizer
{
    public const int MaxLength = 20_000;

    private static readonly string[] Forbidden =
    [
        "@import", "@charset", "@namespace", "@font-face", "url(", "image-set(", "expression(", "javascript:", "vbscript:", "behavior", "-moz-binding", "<", "\\",
    ];

    public static string? Sanitize(string? css)
    {
        if (string.IsNullOrWhiteSpace(css))
        {
            return null;
        }

        if (css.Length > MaxLength)
        {
            throw AppException.Validation("css", $"Custom CSS must be at most {MaxLength / 1000} KB.");
        }

        var stripped = Comments().Replace(css, string.Empty).Trim();
        var lower = stripped.ToLowerInvariant();
        foreach (var token in Forbidden)
        {
            if (lower.Contains(token, StringComparison.Ordinal))
            {
                throw AppException.Validation("css", $"Custom CSS can't contain \"{token}\". External files, scripts and escapes are not allowed.");
            }
        }

        var depth = 0;
        foreach (var c in stripped)
        {
            depth += c == '{' ? 1 : c == '}' ? -1 : 0;
            if (depth < 0)
            {
                throw AppException.Validation("css", "Custom CSS has an unexpected \"}\".");
            }
        }

        if (depth != 0)
        {
            throw AppException.Validation("css", "Custom CSS has an unclosed \"{\".");
        }

        return stripped.Length == 0 ? null : stripped;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();
}
