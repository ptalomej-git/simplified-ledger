using Mediator;

namespace Ledger.Cqrs;

/// <summary>
/// Changes the ledger. Its values are unchecked client input; the handler validates them.
/// Send it without a cancellation token: an operation that has started runs to its end.
/// </summary>
internal interface ISuspenseCommand : ICommand<CommandResult>
{
    string? Reference { get; }

    long? AmountMinor => null;
}
