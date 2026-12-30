using Ledger.Api.Cqrs;
using Npgsql;

namespace Ledger.Api.Features;

/// <summary>Spends the reserved money.</summary>
public sealed record CommitSuspense(string? Reference) : ICommand;

public sealed class CommitSuspenseHandler(NpgsqlDataSource dataSource) : ICommandHandler<CommitSuspense>
{
    public Task<CommandResult> HandleAsync(CommitSuspense command) =>
        SuspenseClosing.CloseAsync(dataSource, command.Reference, SuspenseStatus.Committed,
            "UPDATE ledger SET reserved = reserved - @amount, booked = booked - @amount WHERE id = 1");
}

public static class CommitSuspenseEndpoint
{
    public static void MapCommitSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/commit",
            async (string reference, ICommandHandler<CommitSuspense> handler) =>
                (await handler.HandleAsync(new CommitSuspense(reference))).ToHttp());
}
