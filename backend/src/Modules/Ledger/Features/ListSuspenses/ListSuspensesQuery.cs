using Mediator;

namespace Ledger.Features.ListSuspenses;

/// <summary>
/// Newest first. No limit returns everything; After is the last transaction already received;
/// OpenOnly leaves out committed and unwound transactions.
/// </summary>
internal sealed record ListSuspensesQuery(int? Limit, string? After, bool OpenOnly) : IQuery<SuspensePage?>;
