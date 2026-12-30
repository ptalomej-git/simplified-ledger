using Dapper;
using Npgsql;

namespace Ledger.Api;

public enum Outcome
{
    Created,
    Closed,
    Replayed,
    NotFound,
    ReferenceConflict,
    InsufficientFunds,
    AlreadyClosed
}

public sealed record OperationResult(Outcome Outcome, SuspenseResponse? Suspense = null);

/// <summary>
/// Every write locks the single ledger row first. Writes therefore run strictly one after another,
/// so the checks that follow the lock cannot be invalidated by a concurrent request.
/// </summary>
public sealed class LedgerStore(NpgsqlDataSource dataSource)
{
    private const string SuspenseColumns =
        "reference, amount AS AmountMinor, status, created_at AS CreatedAt, closed_at AS ClosedAt";

    private sealed record Balances(long Booked, long Reserved);

    public async Task InitializeAsync()
    {
        await using var stream = typeof(LedgerStore).Assembly.GetManifestResourceStream("schema.sql")!;
        using var reader = new StreamReader(stream);
        var schema = await reader.ReadToEndAsync();

        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(schema, transaction: transaction);
        await transaction.CommitAsync();
    }

    public async Task<LedgerResponse> GetLedgerAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var balances = await connection.QuerySingleAsync<Balances>(new CommandDefinition(
            "SELECT booked, reserved FROM ledger WHERE id = 1", cancellationToken: cancellationToken));
        return new LedgerResponse("EUR", balances.Booked, balances.Reserved, balances.Booked - balances.Reserved);
    }

    // Writes deliberately ignore client disconnects: an operation that has started runs to its end.
    public async Task<OperationResult> CreateAsync(string reference, long amount)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var balances = await LockLedgerAsync(connection, transaction);
        var existing = await FindAsync(connection, transaction, reference);
        if (existing is not null)
        {
            return existing.AmountMinor == amount
                ? new OperationResult(Outcome.Replayed, existing)
                : new OperationResult(Outcome.ReferenceConflict, existing);
        }

        if (amount > balances.Booked - balances.Reserved)
        {
            return new OperationResult(Outcome.InsufficientFunds);
        }

        await connection.ExecuteAsync(
            "UPDATE ledger SET reserved = reserved + @amount WHERE id = 1", new { amount }, transaction);
        var created = await connection.QuerySingleAsync<SuspenseResponse>(
            $"INSERT INTO suspenses (reference, amount) VALUES (@reference, @amount) RETURNING {SuspenseColumns}",
            new { reference, amount }, transaction);
        await transaction.CommitAsync();
        return new OperationResult(Outcome.Created, created);
    }

    /// <param name="status">The final status: Committed or Unwound.</param>
    public async Task<OperationResult> CloseAsync(string reference, string status)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await LockLedgerAsync(connection, transaction);
        var existing = await FindAsync(connection, transaction, reference);
        if (existing is null)
        {
            return new OperationResult(Outcome.NotFound);
        }

        if (existing.Status != SuspenseStatus.Suspense)
        {
            return existing.Status == status
                ? new OperationResult(Outcome.Replayed, existing)
                : new OperationResult(Outcome.AlreadyClosed, existing);
        }

        // Both ways release the reservation; only a commit also spends the money.
        var spent = status == SuspenseStatus.Committed ? existing.AmountMinor : 0;
        await connection.ExecuteAsync(
            "UPDATE ledger SET reserved = reserved - @released, booked = booked - @spent WHERE id = 1",
            new { released = existing.AmountMinor, spent }, transaction);
        var closed = await connection.QuerySingleAsync<SuspenseResponse>(
            $"UPDATE suspenses SET status = @status, closed_at = now() WHERE reference = @reference RETURNING {SuspenseColumns}",
            new { reference, status }, transaction);
        await transaction.CommitAsync();
        return new OperationResult(Outcome.Closed, closed);
    }

    /// <summary>Position of a transaction in the history, or null when the reference is unknown.</summary>
    public async Task<long?> FindPositionAsync(string reference, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
            "SELECT id FROM suspenses WHERE reference = @reference", new { reference },
            cancellationToken: cancellationToken));
    }

    /// <summary>Newest first, read row by row so that a full list is never held in memory.</summary>
    public async IAsyncEnumerable<SuspenseResponse> ListAsync(
        long? before, int? limit,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = connection.QueryUnbufferedAsync<SuspenseResponse>(
            $"SELECT {SuspenseColumns} FROM suspenses WHERE id < @before ORDER BY id DESC LIMIT @limit",
            new { before = before ?? long.MaxValue, limit = (long?)limit });
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }

    private static Task<Balances> LockLedgerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction) =>
        connection.QuerySingleAsync<Balances>(
            "SELECT booked, reserved FROM ledger WHERE id = 1 FOR UPDATE", transaction: transaction);

    private static Task<SuspenseResponse?> FindAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string reference) =>
        connection.QuerySingleOrDefaultAsync<SuspenseResponse>(
            $"SELECT {SuspenseColumns} FROM suspenses WHERE reference = @reference", new { reference }, transaction);
}
