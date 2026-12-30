namespace Ledger;

internal sealed record LedgerResponse(string Currency, long BookedMinor, long ReservedMinor, long AvailableMinor);

internal sealed record SuspenseResponse(
    string Reference, long AmountMinor, string Status, DateTime CreatedAt, DateTime? ClosedAt);

internal static class SuspenseStatus
{
    public const string Suspense = "Suspense";
    public const string Committed = "Committed";
    public const string Unwound = "Unwound";
}
