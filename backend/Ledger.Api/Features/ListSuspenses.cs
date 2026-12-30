using System.Globalization;
using System.Runtime.CompilerServices;
using Dapper;
using Ledger.Api.Cqrs;
using Ledger.Api.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Ledger.Api.Features;

/// <summary>Newest first. No limit returns everything; After is the last transaction already received.</summary>
public sealed record ListSuspenses(int? Limit, string? After);

/// <param name="NextAfter">Set when there are more transactions after this page.</param>
public sealed record SuspensePage(IAsyncEnumerable<SuspenseResponse> Items, string? NextAfter = null);

/// <summary>Returns null when After is unknown.</summary>
public sealed class ListSuspensesHandler(NpgsqlDataSource dataSource) : IQueryHandler<ListSuspenses, SuspensePage?>
{
    public async Task<SuspensePage?> HandleAsync(ListSuspenses query, CancellationToken cancellationToken)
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
            return new SuspensePage(ReadAsync(before, null, cancellationToken));
        }

        // One extra row tells whether another page exists.
        var rows = await ReadAsync(before, limit + 1L, cancellationToken).ToListAsync(cancellationToken);
        var page = rows.Take(limit).ToAsyncEnumerable();
        return rows.Count > limit ? new SuspensePage(page, rows[limit - 1].Reference) : new SuspensePage(page);
    }

    private async Task<long?> FindPositionAsync(string reference, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
            "SELECT id FROM suspenses WHERE reference = @reference", new { reference },
            cancellationToken: cancellationToken));
    }

    private async IAsyncEnumerable<SuspenseResponse> ReadAsync(
        long before, long? limit, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = connection.QueryUnbufferedAsync<SuspenseResponse>(
            $"SELECT {SuspenseSql.Columns} FROM suspenses WHERE id < @before ORDER BY id DESC LIMIT @limit",
            new { before, limit });
        await foreach (var row in rows.WithCancellation(cancellationToken))
        {
            yield return row;
        }
    }
}

public static class ListSuspensesEndpoint
{
    public static void MapListSuspenses(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/suspenses", async (
            HttpContext context, IQueryHandler<ListSuspenses, SuspensePage?> handler,
            IOptions<PaginationOptions> options, CancellationToken cancellationToken) =>
        {
            var limit = 0;
            var max = options.Value.MaxPageSize;
            if (context.Request.Query.TryGetValue("limit", out var rawLimit)
                && (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit > max))
            {
                return new Error(ErrorKind.Invalid, "invalid_limit",
                    $"The limit must be a whole number from 1 to {max}, or 0 for no limit.").ToHttp();
            }

            var after = context.Request.Query.TryGetValue("after", out var rawAfter) ? rawAfter.ToString() : null;
            var page = after is null || Reference.IsValid(after)
                ? await handler.HandleAsync(new ListSuspenses(limit == 0 ? null : limit, after), cancellationToken)
                : null;
            if (page is null)
            {
                return new Error(ErrorKind.Invalid, "invalid_after",
                    "'after' must be the reference of a recorded transaction.").ToHttp();
            }

            if (page.NextAfter is not null)
            {
                context.Response.Headers.Link = $"</api/suspenses?limit={limit}&after={page.NextAfter}>; rel=\"next\"";
            }

            return Results.Ok(page.Items);
        });
}
