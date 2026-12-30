using Ledger.Cqrs;

namespace Ledger.Features.GetLedger;

internal static class GetLedgerEndpoint
{
    public static void MapGetLedger(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/ledger", (IQueryHandler<GetLedgerQuery, LedgerResponse> handler, CancellationToken cancellationToken) =>
            handler.HandleAsync(new GetLedgerQuery(), cancellationToken));
}
