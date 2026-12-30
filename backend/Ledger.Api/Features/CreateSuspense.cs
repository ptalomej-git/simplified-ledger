using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Api.Cqrs;
using Ledger.Api.Infrastructure;
using Npgsql;

namespace Ledger.Api.Features;

/// <summary>Reserves money. The values are nullable to tell a missing field from a zero or empty one.</summary>
public sealed record CreateSuspense(string? Reference, long? AmountMinor) : ICommand;

public sealed class CreateSuspenseHandler(NpgsqlDataSource dataSource) : ICommandHandler<CreateSuspense>
{
    public async Task<CommandResult> HandleAsync(CreateSuspense command)
    {
        if (!Reference.IsValid(command.Reference))
        {
            return new Error(ErrorKind.Invalid, "invalid_reference", Reference.Rule);
        }

        if (command.AmountMinor is not > 0)
        {
            return new Error(ErrorKind.Invalid, "invalid_amount", "The amount must be a positive whole number of cents.");
        }

        var reference = command.Reference!;
        var amount = command.AmountMinor.Value;
        await using var ledger = await LedgerTransaction.BeginAsync(dataSource);

        // Before the funds check: a replay must succeed even when the money is no longer available.
        var existing = await ledger.FindSuspenseAsync(reference);
        if (existing is not null)
        {
            return existing.AmountMinor == amount
                ? CommandResult.Replay(existing)
                : new Error(ErrorKind.Conflict, "reference_conflict", "This reference is already used with a different amount.");
        }

        if (amount > ledger.Available)
        {
            return new Error(ErrorKind.Conflict, "insufficient_funds", "The amount exceeds the available balance.");
        }

        await ledger.ExecuteAsync("UPDATE ledger SET reserved = reserved + @amount WHERE id = 1", new { amount });
        var created = await ledger.QuerySingleAsync<SuspenseResponse>(
            $"INSERT INTO suspenses (reference, amount) VALUES (@reference, @amount) RETURNING {SuspenseSql.Columns}",
            new { reference, amount });
        await ledger.CommitAsync();
        return CommandResult.Done(created);
    }
}

public static class CreateSuspenseEndpoint
{
    // Web defaults also accept numbers sent as text ("20000"); the contract allows JSON integers only.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        AllowDuplicateProperties = false
    };

    public static void MapCreateSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses", async (
            HttpRequest request, ICommandHandler<CreateSuspense> handler, ILogger<CreateSuspense> logger) =>
        {
            CreateSuspense? command;
            try
            {
                command = await JsonSerializer.DeserializeAsync<CreateSuspense>(
                    request.Body, JsonOptions, request.HttpContext.RequestAborted);
            }
            catch (JsonException)
            {
                // There is no command to handle, so this rejection is logged here.
                var error = new Error(ErrorKind.Invalid, "invalid_body",
                    "Send a JSON object with a text 'reference' and a whole number 'amountMinor' in cents.");
                logger.LogWarning("{Command} rejected: code={Code}", nameof(CreateSuspense), error.Code);
                return error.ToHttp();
            }

            var result = await handler.HandleAsync(command ?? new CreateSuspense(null, null));
            return result.ToHttp(StatusCodes.Status201Created);
        });
}
