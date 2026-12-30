using System.Runtime.CompilerServices;
using Dapper;
using Ledger.Domain;
using Ledger.Infrastructure;
using Mediator;

namespace Ledger.Features.ListSuspenses;

/// <summary>Returns null when After is unknown.</summary>
internal sealed class ListSuspensesHandler(LedgerDatabase database) : IQueryHandler<ListSuspensesQuery, SuspensePage?>
{
    public async ValueTask<SuspensePage?> Handle(ListSuspensesQuery query, CancellationToken cancellationToken)
    {
        var before = long.MaxValue;
        if (query.After is not null)
        {
            var position = await FindPositionAsync(query.After, cancellationToken);
            if (position is null)
            {
                return null;
            }

            before = position.Value;
        }

        if (query.Limit is not { } limit)
        {
            // Read row by row while the response is written, so a full list is never held in memory.
            return new SuspensePage(ReadAsync(before, null, query.OpenOnly, cancellationToken));
        }

        // One extra row tells whether another page exists.
        var rows = await ReadAsync(before, limit + 1L, query.OpenOnly, cancellationToken).ToListAsync(cancellationToken);
        var page = rows.Take(limit).ToAsyncEnumerable();
        return rows.Count > limit ? new SuspensePage(page, rows[limit - 1].Reference) : new SuspensePage(page);
    }

    private async Task<long?> FindPositionAsync(string reference, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
            "SELECT id FROM ledger.suspenses WHERE reference = @reference", new { reference },
            cancellationToken: cancellationToken));
    }

    private async IAsyncEnumerable<SuspenseResponse> ReadAsync(
        long before, long? limit, bool openOnly, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        // The status is a literal, not a parameter: only then is ix_suspenses_open certain to match.
        var filter = openOnly ? $"AND status = '{SuspenseStatus.Suspense}'" : "";
        var rows = connection.QueryUnbufferedAsync<SuspenseResponse>(
            $"SELECT {SuspenseSql.Columns} FROM ledger.suspenses WHERE id < @before {filter} ORDER BY id DESC LIMIT @limit",
            new { before, limit });
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }
}
