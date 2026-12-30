using Ledger.Cqrs;

namespace Ledger.Features.UnwindSuspense;

internal static class UnwindSuspenseEndpoint
{
    public static void MapUnwindSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/unwind",
            async (string reference, ICommandHandler<UnwindSuspenseCommand> handler) =>
                (await handler.HandleAsync(new UnwindSuspenseCommand(reference))).ToHttp());
}
