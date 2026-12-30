using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Ledger.Api;

public static class Endpoints
{
    public static void MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ledger", (LedgerStore store, CancellationToken cancellationToken) =>
            store.GetLedgerAsync(cancellationToken));
        app.MapGet("/api/suspenses", ListAsync);
        app.MapPost("/api/suspenses", CreateAsync);
        app.MapPost("/api/suspenses/{reference}/commit", (string reference, LedgerStore store, ILogger<LedgerStore> logger) =>
            CloseAsync("Commit", reference, SuspenseStatus.Committed, store, logger));
        app.MapPost("/api/suspenses/{reference}/unwind", (string reference, LedgerStore store, ILogger<LedgerStore> logger) =>
            CloseAsync("Unwind", reference, SuspenseStatus.Unwound, store, logger));
    }

    private static async Task<IResult> ListAsync(
        HttpContext context, LedgerStore store, IOptions<PaginationOptions> options, CancellationToken cancellationToken)
    {
        var limit = 0;
        if (context.Request.Query.TryGetValue("limit", out var rawLimit))
        {
            var max = options.Value.MaxPageSize;
            if (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit > max)
            {
                return Problem(400, "invalid_limit",
                    $"The limit must be a whole number from 1 to {max}, or 0 for no limit.");
            }
        }

        long? before = null;
        if (context.Request.Query.TryGetValue("after", out var after))
        {
            before = Reference.IsValid(after) ? await store.FindPositionAsync(after!, cancellationToken) : null;
            if (before is null)
            {
                return Problem(400, "invalid_after", "'after' must be the reference of a recorded transaction.");
            }
        }

        if (limit == 0)
        {
            return Results.Ok(store.ListAsync(before, null, cancellationToken));
        }

        // One extra row tells whether another page exists.
        var page = new List<SuspenseResponse>(limit + 1);
        await foreach (var suspense in store.ListAsync(before, limit + 1, cancellationToken))
        {
            page.Add(suspense);
        }

        if (page.Count > limit)
        {
            page.RemoveAt(limit);
            context.Response.Headers.Link = $"</api/suspenses?limit={limit}&after={page[^1].Reference}>; rel=\"next\"";
        }

        return Results.Ok(page);
    }

    private static async Task<IResult> CreateAsync(HttpRequest http, LedgerStore store, ILogger<LedgerStore> logger)
    {
        CreateSuspenseRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<CreateSuspenseRequest>(
                http.Body, JsonOptions, http.HttpContext.RequestAborted);
        }
        catch (JsonException)
        {
            return Reject(logger, "Create", null, null, 400, "invalid_body",
                "Send a JSON object with a text 'reference' and a whole number 'amountMinor' in cents.");
        }

        if (!Reference.IsValid(request?.Reference))
        {
            return Reject(logger, "Create", request?.Reference, request?.AmountMinor, 400, "invalid_reference", Reference.Rule);
        }

        if (request!.AmountMinor is not > 0)
        {
            return Reject(logger, "Create", request.Reference, request.AmountMinor, 400, "invalid_amount",
                "The amount must be a positive whole number of cents.");
        }

        var reference = request.Reference!;
        var amount = request.AmountMinor.Value;
        var result = await store.CreateAsync(reference, amount);
        switch (result.Outcome)
        {
            case Outcome.Created:
                Accept(logger, "Create", result);
                return Results.Json(result.Suspense, statusCode: 201);
            case Outcome.Replayed:
                Accept(logger, "Create", result);
                return Results.Ok(result.Suspense);
            case Outcome.ReferenceConflict:
                return Reject(logger, "Create", reference, amount, 409, "reference_conflict",
                    "This reference is already used with a different amount.");
            case Outcome.InsufficientFunds:
                return Reject(logger, "Create", reference, amount, 409, "insufficient_funds",
                    "The amount exceeds the available balance.");
            default:
                throw new InvalidOperationException($"Unexpected outcome {result.Outcome}.");
        }
    }

    private static async Task<IResult> CloseAsync(
        string operation, string reference, string status, LedgerStore store, ILogger logger)
    {
        if (!Reference.IsValid(reference))
        {
            return Reject(logger, operation, reference, null, 400, "invalid_reference", Reference.Rule);
        }

        var result = await store.CloseAsync(reference, status);
        switch (result.Outcome)
        {
            case Outcome.Closed or Outcome.Replayed:
                Accept(logger, operation, result);
                return Results.Ok(result.Suspense);
            case Outcome.NotFound:
                return Reject(logger, operation, reference, null, 404, "unknown_reference",
                    "No transaction with this reference exists.");
            case Outcome.AlreadyClosed:
                return Reject(logger, operation, reference, result.Suspense!.AmountMinor, 409, "already_closed",
                    $"This transaction is already {result.Suspense.Status.ToLowerInvariant()}.");
            default:
                throw new InvalidOperationException($"Unexpected outcome {result.Outcome}.");
        }
    }

    // Web defaults also accept numbers sent as text ("20000"); the contract allows JSON integers only.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict,
        AllowDuplicateProperties = false
    };

    private static void Accept(ILogger logger, string operation, OperationResult result) =>
        logger.LogInformation(
            "{Operation} succeeded: reference={Reference} amountMinor={AmountMinor} status={Status} replay={Replay}",
            operation, result.Suspense!.Reference, result.Suspense.AmountMinor, result.Suspense.Status,
            result.Outcome == Outcome.Replayed);

    private static ProblemHttpResult Reject(
        ILogger logger, string operation, string? reference, long? amount, int statusCode, string code, string detail)
    {
        // An invalid reference is untrusted text: keep it short and on one line.
        var safeReference = reference is null
            ? null
            : new string(reference.Take(64).Select(c => char.IsControl(c) ? '?' : c).ToArray());
        logger.LogWarning(
            "{Operation} rejected: reference={Reference} amountMinor={AmountMinor} code={Code} httpStatus={HttpStatus}",
            operation, safeReference, amount, code, statusCode);
        return Problem(statusCode, code, detail);
    }

    private static ProblemHttpResult Problem(int statusCode, string code, string detail) =>
        TypedResults.Problem(detail, statusCode: statusCode,
            extensions: new Dictionary<string, object?> { ["code"] = code });
}
