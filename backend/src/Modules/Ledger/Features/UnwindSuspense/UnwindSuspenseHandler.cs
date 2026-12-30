using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;
using Mediator;

namespace Ledger.Features.UnwindSuspense;

internal sealed class UnwindSuspenseHandler(LedgerDatabase database) : ICommandHandler<UnwindSuspenseCommand, CommandResult>
{
    public ValueTask<CommandResult> Handle(UnwindSuspenseCommand command, CancellationToken cancellationToken) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Unwound,
            "UPDATE ledger.ledger SET reserved = reserved - @amount WHERE id = 1");
}
