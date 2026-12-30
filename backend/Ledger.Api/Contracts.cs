namespace Ledger.Api;

public sealed record LedgerResponse(string Currency, long BookedMinor, long ReservedMinor, long AvailableMinor);

public sealed record SuspenseResponse(
    string Reference, long AmountMinor, string Status, DateTime CreatedAt, DateTime? ClosedAt);

public static class SuspenseStatus
{
    public const string Suspense = "Suspense";
    public const string Committed = "Committed";
    public const string Unwound = "Unwound";
}
