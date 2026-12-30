using Ledger.Cqrs;
using Mediator;

namespace Ledger.Features.UnwindSuspense;

internal static class UnwindSuspenseEndpoint
{
    public static void MapUnwindSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/unwind",
            async (string reference, ISender sender) =>
                (await sender.Send(new UnwindSuspenseCommand(reference))).ToHttp());
}
