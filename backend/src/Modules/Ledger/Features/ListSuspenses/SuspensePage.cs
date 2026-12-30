namespace Ledger.Features.ListSuspenses;

/// <param name="NextAfter">Set when there are more transactions after this page.</param>
internal sealed record SuspensePage(IAsyncEnumerable<SuspenseResponse> Items, string? NextAfter = null);
