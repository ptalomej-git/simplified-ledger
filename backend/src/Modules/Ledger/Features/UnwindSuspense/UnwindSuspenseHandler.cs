using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;

namespace Ledger.Features.UnwindSuspense;

internal sealed class UnwindSuspenseHandler(LedgerDatabase database) : ICommandHandler<UnwindSuspenseCommand>
{
    public Task<CommandResult> HandleAsync(UnwindSuspenseCommand command) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Unwound,
            "UPDATE ledger.ledger SET reserved = reserved - @amount WHERE id = 1");
}
