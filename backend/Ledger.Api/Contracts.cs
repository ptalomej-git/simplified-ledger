using System.Text.RegularExpressions;

namespace Ledger.Api;

public sealed record LedgerResponse(string Currency, long BookedMinor, long ReservedMinor, long AvailableMinor);

public sealed record SuspenseResponse(
    string Reference, long AmountMinor, string Status, DateTime CreatedAt, DateTime? ClosedAt);

/// <summary>Nullable, so that a missing field is told apart from a zero or empty one.</summary>
public sealed record CreateSuspenseRequest(string? Reference, long? AmountMinor);

public static class SuspenseStatus
{
    public const string Suspense = "Suspense";
    public const string Committed = "Committed";
    public const string Unwound = "Unwound";
}

public static partial class Reference
{
    public const string Rule =
        "The reference must be 1 to 64 characters: Latin letters, digits, '-', '_', '.' or '~'.";

    // "." and ".." are refused: URL path normalization would make them unreachable for commit and unwind.
    public static bool IsValid(string? value) =>
        value is not null and not "." and not ".." && Allowed().IsMatch(value);

    [GeneratedRegex(@"\A[A-Za-z0-9._~-]{1,64}\z")]
    private static partial Regex Allowed();
}
