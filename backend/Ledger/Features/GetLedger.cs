using Dapper;
using Ledger.Cqrs;
using Ledger.Infrastructure;

namespace Ledger.Features;

internal sealed record GetLedger;

internal sealed class GetLedgerHandler(LedgerDatabase database) : IQueryHandler<GetLedger, LedgerResponse>
{
    public async Task<LedgerResponse> HandleAsync(GetLedger query, CancellationToken cancellationToken)
    {
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleAsync<LedgerResponse>(new CommandDefinition(
            """
            SELECT 'EUR' AS Currency, booked AS BookedMinor, reserved AS ReservedMinor,
                   booked - reserved AS AvailableMinor
            FROM ledger.ledger WHERE id = 1
            """,
            cancellationToken: cancellationToken));
    }
}

internal static class GetLedgerEndpoint
{
    public static void MapGetLedger(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/ledger", (IQueryHandler<GetLedger, LedgerResponse> handler, CancellationToken cancellationToken) =>
            handler.HandleAsync(new GetLedger(), cancellationToken));
}
