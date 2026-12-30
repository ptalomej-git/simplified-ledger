using Ledger.Cqrs;

namespace Ledger.Features.CommitSuspense;

/// <summary>Spends the reserved money.</summary>
internal sealed record CommitSuspenseCommand(string? Reference) : ISuspenseCommand;
