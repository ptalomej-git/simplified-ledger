using System.Globalization;
using Ledger.Cqrs;
using Ledger.Domain;
using Mediator;
using Microsoft.Extensions.Options;

namespace Ledger.Features.ListSuspenses;

internal static class ListSuspensesEndpoint
{
    public static void MapListSuspenses(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/suspenses", async (
            HttpContext context, ISender sender,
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

            var openOnly = false;
            if (context.Request.Query.TryGetValue("open", out var rawOpen) && !bool.TryParse(rawOpen, out openOnly))
            {
                return new Error(ErrorKind.Invalid, "invalid_open", "'open' must be true or false.").ToHttp();
            }

            var after = context.Request.Query.TryGetValue("after", out var rawAfter) ? rawAfter.ToString() : null;
            var page = after is null || Reference.IsValid(after)
                ? await sender.Send(new ListSuspensesQuery(limit == 0 ? null : limit, after, openOnly), cancellationToken)
                : null;
            if (page is null)
            {
                return new Error(ErrorKind.Invalid, "invalid_after",
                    "'after' must be the reference of a recorded transaction.").ToHttp();
            }

            if (page.NextAfter is not null)
            {
                var filter = openOnly ? "&open=true" : "";
                context.Response.Headers.Link = $"</api/suspenses?limit={limit}&after={page.NextAfter}{filter}>; rel=\"next\"";
            }

            return Results.Ok(page.Items);
        });
}
