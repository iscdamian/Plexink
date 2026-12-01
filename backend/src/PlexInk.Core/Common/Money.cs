using PlexInk.Core.Domain;

namespace PlexInk.Core.Common;

/// <summary>Integer minor-unit money math. No floating point anywhere.</summary>
public static class Money
{
    public static readonly IReadOnlySet<string> Currencies = new HashSet<string>(StringComparer.Ordinal) { "USD", "MXN" };

    public const long MaxMinor = 100_000_000_00; // 100 million major units

    public static bool IsCurrency(string? value) => value is not null && Currencies.Contains(value);

    /// <summary>Required deposit for a quote. Percent rounds half up to the nearest minor unit.</summary>
    public static long Deposit(long totalMinor, DepositKind kind, long value) => kind switch
    {
        DepositKind.None => 0,
        DepositKind.Fixed => value,
        DepositKind.Percent => ((totalMinor * value) + 50) / 100,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
