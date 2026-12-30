using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;
using Mediator;

namespace Ledger.Features.CreateSuspense;

internal sealed class CreateSuspenseHandler(LedgerDatabase database) : ICommandHandler<CreateSuspenseCommand, CommandResult>
{
    public async ValueTask<CommandResult> Handle(CreateSuspenseCommand command, CancellationToken cancellationToken)
    {
        if (!Reference.IsValid(command.Reference))
        {
            return new Error(ErrorKind.Invalid, "invalid_reference", Reference.Rule);
        }

        if (command.AmountMinor is not > 0)
        {
            return new Error(ErrorKind.Invalid, "invalid_amount", "The amount must be a positive whole number of cents.");
        }

        var reference = command.Reference!;
        var amount = command.AmountMinor.Value;
        await using var transaction = await LedgerTransaction.BeginAsync(database);
        var available = await transaction.LockLedgerAsync();

        // Before the funds check: a replay must succeed even when the money is no longer available.
        var existing = await transaction.FindSuspenseAsync(reference);
        if (existing is not null)
        {
            return existing.AmountMinor == amount
                ? CommandResult.Replay(existing)
                : new Error(ErrorKind.Conflict, "reference_conflict", "This reference is already used with a different amount.");
        }

        if (amount > available)
        {
            return new Error(ErrorKind.Conflict, "insufficient_funds", "The amount exceeds the available balance.");
        }

        await transaction.ExecuteAsync("UPDATE ledger.ledger SET reserved = reserved + @amount WHERE id = 1", new { amount });
        var created = await transaction.QuerySingleAsync<SuspenseResponse>(
            $"INSERT INTO ledger.suspenses (reference, amount) VALUES (@reference, @amount) RETURNING {SuspenseSql.Columns}",
            new { reference, amount });
        await transaction.CommitAsync();
        return CommandResult.Done(created);
    }
}
