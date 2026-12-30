using Ledger.Cqrs;
using Ledger.Domain;
using Ledger.Infrastructure;

namespace Ledger.Features;

/// <summary>
/// What commit and unwind have in common: the lookup, the rules for final states and the status change.
/// They differ only in what happens to the balances.
/// </summary>
internal static class SuspenseClosing
{
    public static async ValueTask<CommandResult> CloseAsync(
        LedgerDatabase database, string? reference, string finalStatus, string updateBalances)
    {
        if (!Reference.IsValid(reference))
        {
            return new Error(ErrorKind.Invalid, "invalid_reference", Reference.Rule);
        }

        await using var transaction = await LedgerTransaction.BeginAsync(database);
        await transaction.LockLedgerAsync();
        var suspense = await transaction.FindSuspenseAsync(reference!);
        if (suspense is null)
        {
            return new Error(ErrorKind.NotFound, "unknown_reference", "No transaction with this reference exists.");
        }

        if (suspense.Status != SuspenseStatus.Suspense)
        {
            return suspense.Status == finalStatus
                ? CommandResult.Replay(suspense)
                : new Error(ErrorKind.Conflict, "already_closed",
                    $"This transaction is already {suspense.Status.ToLowerInvariant()}.");
        }

        await transaction.ExecuteAsync(updateBalances, new { amount = suspense.AmountMinor });
        var closed = await transaction.QuerySingleAsync<SuspenseResponse>(
            $"""
             UPDATE ledger.suspenses SET status = @finalStatus, closed_at = now()
             WHERE reference = @reference
             RETURNING {SuspenseSql.Columns}
             """,
            new { reference, finalStatus });
        await transaction.CommitAsync();
        return CommandResult.Done(closed);
    }
}
