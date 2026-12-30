using System.Globalization;
using Ledger.Cqrs;
using Ledger.Domain;
using Microsoft.Extensions.Options;

namespace Ledger.Features.ListSuspenses;

internal static class ListSuspensesEndpoint
{
    public static void MapListSuspenses(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/suspenses", async (
            HttpContext context, IQueryHandler<ListSuspensesQuery, SuspensePage?> handler,
            IOptions<PaginationOptions> options, CancellationToken cancellationToken) =>
        {
            var limit = 0;
            var max = options.Value.MaxPageSize;
            if (context.Request.Query.TryGetValue("limit", out var rawLimit)
                && (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit > max))
            {
                return new Error(ErrorKind.Invalid, "invalid_limit",
                    $"The limit must be a whole number from 1 to {max}, or 0 for no limit.").ToHttp();
            }

            var after = context.Request.Query.TryGetValue("after", out var rawAfter) ? rawAfter.ToString() : null;
            var page = after is null || Reference.IsValid(after)
                ? await handler.HandleAsync(new ListSuspensesQuery(limit == 0 ? null : limit, after), cancellationToken)
                : null;
            if (page is null)
            {
                return new Error(ErrorKind.Invalid, "invalid_after",
                    "'after' must be the reference of a recorded transaction.").ToHttp();
            }

            if (page.NextAfter is not null)
            {
                context.Response.Headers.Link = $"</api/suspenses?limit={limit}&after={page.NextAfter}>; rel=\"next\"";
            }

            return Results.Ok(page.Items);
        });
}
