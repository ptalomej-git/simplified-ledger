using Ledger.Cqrs;

namespace Ledger.Features.CommitSuspense;

internal static class CommitSuspenseEndpoint
{
    public static void MapCommitSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/commit",
            async (string reference, ICommandHandler<CommitSuspenseCommand> handler) =>
                (await handler.HandleAsync(new CommitSuspenseCommand(reference))).ToHttp());
}
