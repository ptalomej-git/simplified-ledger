using System.Net;
using System.Net.Http.Json;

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
            seen.AddRange(await ReadReferencesAsync(response));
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

    [Fact]
    public async Task Open_filter_returns_only_open_suspenses_on_every_page()
    {
        await CreateManyAsync(7);
        await CommitAsync("TX-6");
        await UnwindAsync("TX-3");

        var first = await Client.GetAsync("/api/suspenses?limit=3&open=true");
        var next = Assert.Single(first.Headers.GetValues("Link")).Split('<', '>')[1];
        var second = await Client.GetAsync(next);

        Assert.Equal(["TX-7", "TX-5", "TX-4"], await ReadReferencesAsync(first));
        Assert.Equal(["TX-2", "TX-1"], await ReadReferencesAsync(second));
        Assert.False(second.Headers.Contains("Link"));
        Assert.Equal(5, (await ListAsync("?open=true")).Count);
        Assert.Equal(7, (await ListAsync("?open=false")).Count);
    }

    [Fact]
    public async Task Open_filter_uses_its_index()
    {
        await ExecuteSqlAsync("""
            INSERT INTO ledger.suspenses (reference, amount, status, closed_at)
            SELECT 'OLD-' || i, 1, 'Unwound', now() FROM generate_series(1, 20000) i;
            ANALYZE ledger.suspenses;
            """);
        await CreateManyAsync(3);

        Assert.Equal(3, (await ListAsync("?open=true&limit=5")).Count);

        await RestartAppAsync(); // PostgreSQL publishes the statistics of a connection when it closes.
        Assert.Equal(["1"], await QuerySqlAsync(
            "SELECT idx_scan::text FROM pg_stat_user_indexes WHERE indexrelname = 'ix_suspenses_open'"));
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
    [InlineData("open=")]
    [InlineData("open=yes")]
    public async Task Invalid_parameters_are_rejected(string query)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.GetAsync($"/api/suspenses?{query}")).StatusCode);
    }

    private static async Task<IEnumerable<string>> ReadReferencesAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<List<SuspenseResponse>>())!.Select(s => s.Reference);

    private async Task CreateManyAsync(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await CreateAsync($"TX-{i}", 1);
        }
    }
}
