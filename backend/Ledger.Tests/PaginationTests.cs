using System.Net;
using System.Net.Http.Json;
using Ledger.Api;

namespace Ledger.Tests;

public class PaginationTests : LedgerTest
{
    [Theory]
    [InlineData("")]
    [InlineData("?limit=0")]
    public async Task Without_a_limit_everything_is_returned(string query)
    {
        await CreateManyAsync(MaxPageSize + 3);

        var response = await Client.GetAsync($"/api/suspenses{query}");

        Assert.Equal(MaxPageSize + 3, (await response.Content.ReadFromJsonAsync<List<SuspenseResponse>>())!.Count);
        Assert.False(response.Headers.Contains("Link"));
    }

    [Fact]
    public async Task Pages_contain_every_transaction_once_even_while_new_ones_arrive()
    {
        await CreateManyAsync(7);
        var seen = new List<string>();
        var next = "/api/suspenses?limit=3";

        while (next is not null)
        {
            var response = await Client.GetAsync(next);
            seen.AddRange((await response.Content.ReadFromJsonAsync<List<SuspenseResponse>>())!.Select(s => s.Reference));
            next = response.Headers.TryGetValues("Link", out var link) ? link.Single().Split('<', '>')[1] : null;
            await CreateAsync($"NEW-{seen.Count}", 1);
        }

        Assert.Equal(["TX-7", "TX-6", "TX-5", "TX-4", "TX-3", "TX-2", "TX-1"], seen);
    }

    [Fact]
    public async Task Last_page_that_is_exactly_full_has_no_next_link()
    {
        await CreateManyAsync(MaxPageSize);

        var response = await Client.GetAsync($"/api/suspenses?limit={MaxPageSize}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Link"));
    }

    [Theory]
    [InlineData("limit=-1")]
    [InlineData("limit=6")]
    [InlineData("limit=abc")]
    [InlineData("limit=1.5")]
    [InlineData("limit=")]
    [InlineData("limit=99999999999")]
    [InlineData("limit=1&limit=2")]
    [InlineData("after=UNKNOWN")]
    [InlineData("after=")]
    public async Task Invalid_parameters_are_rejected(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync($"/api/suspenses?{query}")).StatusCode);
    }

    private async Task CreateManyAsync(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await CreateAsync($"TX-{i}", 1);
        }
    }
}
