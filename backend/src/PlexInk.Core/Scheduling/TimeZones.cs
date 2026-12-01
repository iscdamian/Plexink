namespace PlexInk.Core.Scheduling;

public static class TimeZones
{
    /// <summary>Timezones offered in the UI. Any valid IANA id is accepted.</summary>
    public static readonly IReadOnlyList<string> Common =
    [
        "America/Los_Angeles", "America/Phoenix", "America/Denver", "America/Chicago", "America/New_York", "America/Anchorage", "Pacific/Honolulu",
        "America/Tijuana", "America/Hermosillo", "America/Mazatlan", "America/Chihuahua", "America/Monterrey", "America/Mexico_City", "America/Merida", "America/Cancun",
    ];

    public static bool IsValid(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 64)
        {
            return false;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id).HasIanaId;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    public static TimeZoneInfo Get(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);

    /// <summary>
    /// Converts a local wall-clock time to an instant. Times inside a spring-forward gap shift forward (02:30 → 03:30);
    /// ambiguous fall-back times resolve to the first (earlier) occurrence.
    /// </summary>
    public static DateTimeOffset ToInstant(DateOnly date, TimeOnly time, TimeZoneInfo tz)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        TimeSpan offset;
        if (tz.IsInvalidTime(local))
        {
            offset = tz.GetUtcOffset(local.AddHours(-12));
        }
        else if (tz.IsAmbiguousTime(local))
        {
            offset = tz.GetAmbiguousTimeOffsets(local).Max();
        }
        else
        {
            offset = tz.GetUtcOffset(local);
        }

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static DateTimeOffset ToLocal(DateTimeOffset instant, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(instant, tz);

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo tz) => DateOnly.FromDateTime(ToLocal(instant, tz).DateTime);
}
