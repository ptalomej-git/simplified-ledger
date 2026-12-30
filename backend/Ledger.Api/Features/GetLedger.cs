using Dapper;
using Ledger.Api.Cqrs;
using Npgsql;

namespace Ledger.Api.Features;

public sealed record GetLedger;

public sealed class GetLedgerHandler(NpgsqlDataSource dataSource) : IQueryHandler<GetLedger, LedgerResponse>
{
    public async Task<LedgerResponse> HandleAsync(GetLedger query, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleAsync<LedgerResponse>(new CommandDefinition(
            """
            SELECT 'EUR' AS Currency, booked AS BookedMinor, reserved AS ReservedMinor,
                   booked - reserved AS AvailableMinor
            FROM ledger WHERE id = 1
            """,
            cancellationToken: cancellationToken));
    }
}

public static class GetLedgerEndpoint
{
    public static void MapGetLedger(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/ledger", (IQueryHandler<GetLedger, LedgerResponse> handler, CancellationToken cancellationToken) =>
            handler.HandleAsync(new GetLedger(), cancellationToken));
}
