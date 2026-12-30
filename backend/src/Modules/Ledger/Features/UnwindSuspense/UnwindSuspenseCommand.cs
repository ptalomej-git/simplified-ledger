using Ledger.Cqrs;

namespace Ledger.Features.UnwindSuspense;

/// <summary>Releases the reserved money.</summary>
internal sealed record UnwindSuspenseCommand(string? Reference) : ISuspenseCommand;
