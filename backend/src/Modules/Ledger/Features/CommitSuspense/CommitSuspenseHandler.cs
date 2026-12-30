using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;
using Mediator;

namespace Ledger.Features.CommitSuspense;

internal sealed class CommitSuspenseHandler(LedgerDatabase database) : ICommandHandler<CommitSuspenseCommand, CommandResult>
{
    public ValueTask<CommandResult> Handle(CommitSuspenseCommand command, CancellationToken cancellationToken) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Committed,
            "UPDATE ledger.ledger SET reserved = reserved - @amount, booked = booked - @amount WHERE id = 1");
}
