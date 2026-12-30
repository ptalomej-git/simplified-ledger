using Ledger.Api.Cqrs;
using Npgsql;

namespace Ledger.Api.Features;

/// <summary>Releases the reserved money.</summary>
public sealed record UnwindSuspense(string? Reference) : ICommand;

public sealed class UnwindSuspenseHandler(NpgsqlDataSource dataSource) : ICommandHandler<UnwindSuspense>
{
    public Task<CommandResult> HandleAsync(UnwindSuspense command) =>
        SuspenseClosing.CloseAsync(dataSource, command.Reference, SuspenseStatus.Unwound,
            "UPDATE ledger SET reserved = reserved - @amount WHERE id = 1");
}

public static class UnwindSuspenseEndpoint
{
    public static void MapUnwindSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses/{reference}/unwind",
            async (string reference, ICommandHandler<UnwindSuspense> handler) =>
                (await handler.HandleAsync(new UnwindSuspense(reference))).ToHttp());
}
