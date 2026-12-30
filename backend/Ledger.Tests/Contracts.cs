namespace Ledger.Tests;

// Written out again on purpose: the tests see the API as a client does, not through the module's internal types.
public sealed record LedgerResponse(string Currency, long BookedMinor, long ReservedMinor, long AvailableMinor);

public sealed record SuspenseResponse(
    string Reference, long AmountMinor, string Status, DateTime CreatedAt, DateTime? ClosedAt);
