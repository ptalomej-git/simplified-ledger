using Dapper;
using Npgsql;

namespace Ledger.Infrastructure;

/// <summary>
/// The database transaction of one command. Every command calls <see cref="LockLedgerAsync"/> first, so commands run
/// strictly one after another and nothing a handler checks can be changed by a concurrent request.
/// Without <see cref="CommitAsync"/> everything is rolled back.
/// </summary>
internal sealed class LedgerTransaction : IAsyncDisposable
{
    private readonly NpgsqlConnection _connection;
    private readonly NpgsqlTransaction _transaction;

    private LedgerTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        _connection = connection;
        _transaction = transaction;
    }

    public static async Task<LedgerTransaction> BeginAsync(LedgerDatabase database)
    {
        var connection = await database.OpenConnectionAsync();
        try
        {
            return new LedgerTransaction(connection, await connection.BeginTransactionAsync());
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Locks the single ledger row until the transaction ends and returns the available balance.</summary>
    public Task<long> LockLedgerAsync() =>
        QuerySingleAsync<long>("SELECT booked - reserved FROM ledger.ledger WHERE id = 1 FOR UPDATE");

    public Task<SuspenseResponse?> FindSuspenseAsync(string reference) =>
        _connection.QuerySingleOrDefaultAsync<SuspenseResponse>(
            $"SELECT {SuspenseSql.Columns} FROM ledger.suspenses WHERE reference = @reference", new { reference }, _transaction);

    public Task ExecuteAsync(string sql, object parameters) =>
        _connection.ExecuteAsync(sql, parameters, _transaction);

    public Task<T> QuerySingleAsync<T>(string sql, object? parameters = null) =>
        _connection.QuerySingleAsync<T>(sql, parameters, _transaction);

    public Task CommitAsync() => _transaction.CommitAsync();

    public async ValueTask DisposeAsync()
    {
        await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }
}

internal static class SuspenseSql
{
    /// <summary>Column list that Dapper maps to <see cref="SuspenseResponse"/>.</summary>
    public const string Columns =
        "reference, amount AS AmountMinor, status, created_at AS CreatedAt, closed_at AS ClosedAt";
}
