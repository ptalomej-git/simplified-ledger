using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;

namespace Ledger.Features.CommitSuspense;

internal sealed class CommitSuspenseHandler(LedgerDatabase database) : ICommandHandler<CommitSuspenseCommand>
{
    public Task<CommandResult> HandleAsync(CommitSuspenseCommand command) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Committed,
            "UPDATE ledger.ledger SET reserved = reserved - @amount, booked = booked - @amount WHERE id = 1");
}
