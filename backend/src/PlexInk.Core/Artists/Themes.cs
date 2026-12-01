namespace PlexInk.Core.Artists;

/// <summary>The 10 portfolio themes (visual definitions live in the frontend as CSS variables).</summary>
public static class Themes
{
    public static readonly IReadOnlyList<string> Keys = ["ink", "paper", "bone", "neon", "crimson", "jade", "sakura", "desert", "midnight", "brutal"];

    public static bool IsValid(string? key) => key is not null && Keys.Contains(key);
}
