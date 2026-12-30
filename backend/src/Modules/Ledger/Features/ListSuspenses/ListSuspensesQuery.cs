using Mediator;

namespace Ledger.Features.ListSuspenses;

/// <summary>Newest first. No limit returns everything; After is the last transaction already received.</summary>
internal sealed record ListSuspensesQuery(int? Limit, string? After) : IQuery<SuspensePage?>;
