using Ledger.Cqrs;
using Ledger.Infrastructure;

namespace Ledger.Features;

/// <summary>Releases the reserved money.</summary>
internal sealed record UnwindSuspense(string? Reference) : ICommand;

internal sealed class UnwindSuspenseHandler(LedgerDatabase database) : ICommandHandler<UnwindSuspense>
{
    public Task<CommandResult> HandleAsync(UnwindSuspense command) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Unwound,
            "UPDATE ledger.ledger SET reserved = reserved - @amount WHERE id = 1");
}

internal static class UnwindSuspenseEndpoint
{
    public static void MapUnwindSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/unwind",
            async (string reference, ICommandHandler<UnwindSuspense> handler) =>
                (await handler.HandleAsync(new UnwindSuspense(reference))).ToHttp());
}
