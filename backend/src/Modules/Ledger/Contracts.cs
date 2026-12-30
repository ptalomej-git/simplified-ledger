namespace Ledger;

internal sealed record LedgerResponse(string Currency, long BookedMinor, long ReservedMinor, long AvailableMinor);

internal sealed record SuspenseResponse(
    string Reference, long AmountMinor, string Status, DateTime CreatedAt, DateTime? ClosedAt);
