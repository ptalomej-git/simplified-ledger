using Ledger.Cqrs;

namespace Ledger.Features.CreateSuspense;

/// <summary>Reserves money. The values are nullable to tell a missing field from a zero or empty one.</summary>
internal sealed record CreateSuspenseCommand(string? Reference, long? AmountMinor) : ISuspenseCommand;
