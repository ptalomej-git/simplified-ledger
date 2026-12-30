using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Cqrs;
using Mediator;

namespace Ledger.Features.CreateSuspense;

internal static class CreateSuspenseEndpoint
{
    // Web defaults also accept numbers sent as text ("20000"); the contract allows JSON integers only.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        AllowDuplicateProperties = false
    };

    public static void MapCreateSuspense(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/suspenses", async (
            HttpRequest request, ISender sender, ILogger<CreateSuspenseCommand> logger) =>
        {
            CreateSuspenseCommand? command;
            try
            {
                command = await JsonSerializer.DeserializeAsync<CreateSuspenseCommand>(
                    request.Body, JsonOptions, request.HttpContext.RequestAborted);
            }
            catch (JsonException)
            {
                // There is no command to handle, so this rejection is logged here.
                var error = new Error(ErrorKind.Invalid, "invalid_body",
                    "Send a JSON object with a text 'reference' and a whole number 'amountMinor' in cents.");
                logger.LogWarning("{Command} rejected: code={Code} traceId={TraceId}",
                    nameof(CreateSuspenseCommand), error.Code, Activity.Current?.Id);
                return error.ToHttp();
            }

            var result = await sender.Send(command ?? new CreateSuspenseCommand(null, null));
            return result.ToHttp(StatusCodes.Status201Created);
        });
}
