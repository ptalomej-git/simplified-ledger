using Ledger.Cqrs;
using Ledger.Infrastructure;

namespace Ledger.Features;

/// <summary>Spends the reserved money.</summary>
internal sealed record CommitSuspense(string? Reference) : ICommand;

internal sealed class CommitSuspenseHandler(LedgerDatabase database) : ICommandHandler<CommitSuspense>
{
    public Task<CommandResult> HandleAsync(CommitSuspense command) =>
        SuspenseClosing.CloseAsync(database, command.Reference, SuspenseStatus.Committed,
            "UPDATE ledger.ledger SET reserved = reserved - @amount, booked = booked - @amount WHERE id = 1");
}

internal static class CommitSuspenseEndpoint
{
    public static void MapCommitSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/commit",
            async (string reference, ICommandHandler<CommitSuspense> handler) =>
                (await handler.HandleAsync(new CommitSuspense(reference))).ToHttp());
}
