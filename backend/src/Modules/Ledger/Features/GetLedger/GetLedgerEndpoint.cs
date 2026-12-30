using Mediator;

namespace Ledger.Features.GetLedger;

internal static class GetLedgerEndpoint
{
    public static void MapGetLedger(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/ledger", (ISender sender, CancellationToken cancellationToken) =>
            sender.Send(new GetLedgerQuery(), cancellationToken));
}
