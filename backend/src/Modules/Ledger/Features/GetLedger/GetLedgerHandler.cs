using Dapper;
using Ledger.Cqrs;
using Ledger.Infrastructure;

namespace Ledger.Features.GetLedger;

internal sealed class GetLedgerHandler(LedgerDatabase database) : IQueryHandler<GetLedgerQuery, LedgerResponse>
{
    public async Task<LedgerResponse> HandleAsync(GetLedgerQuery query, CancellationToken cancellationToken)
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
