using Ledger.Cqrs;
using Mediator;

namespace Ledger.Features.CommitSuspense;

internal static class CommitSuspenseEndpoint
{
    public static void MapCommitSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/commit",
            async (string reference, ISender sender) =>
                (await sender.Send(new CommitSuspenseCommand(reference))).ToHttp());
}
