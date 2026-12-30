using System.Net;

namespace Ledger.Tests;

public class ConcurrencyTests : LedgerTest
{
    [Fact]
    public async Task Identical_creations_reserve_once()
    {
        var statuses = await RunAsync(20, _ => CreateAsync("SAME", 1_000));

        Assert.Single(statuses, HttpStatusCode.Created);
        Assert.Equal(19, statuses.Count(s => s == HttpStatusCode.OK));
        await AssertLedgerAsync(booked: 100_000, reserved: 1_000);
    }

    [Fact]
    public async Task One_reference_with_different_amounts_is_created_once()
    {
        var statuses = await RunAsync(20, i => CreateAsync("SAME", 1_000 + i));

        Assert.Single(statuses, HttpStatusCode.Created);
        Assert.Equal(19, statuses.Count(s => s == HttpStatusCode.Conflict));
        var winner = Assert.Single(await ListAsync());
        await AssertLedgerAsync(booked: 100_000, reserved: winner.AmountMinor);
    }

    [Fact]
    public async Task Competing_creations_cannot_overspend()
    {
        var statuses = await RunAsync(20, i => CreateAsync($"TX-{i}", 10_000));

        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.Conflict));
        await AssertLedgerAsync(booked: 100_000, reserved: 100_000);
    }

    [Fact]
    public async Task Commit_and_unwind_race_has_one_winner()
    {
        long spent = 0;
        for (var round = 0; round < 20; round++)
        {
            var reference = $"RACE-{round}";
            await CreateAsync(reference, 1_000);

            var statuses = await RunAsync(10, i => i % 2 == 0 ? CommitAsync(reference) : UnwindAsync(reference));

            var commits = statuses.Where((_, i) => i % 2 == 0).Distinct().ToList();
            var unwinds = statuses.Where((_, i) => i % 2 == 1).Distinct().ToList();
            var committed = (await ListAsync("?limit=1"))[0].Status == "Committed";
            Assert.Equal([committed ? HttpStatusCode.OK : HttpStatusCode.Conflict], commits);
            Assert.Equal([committed ? HttpStatusCode.Conflict : HttpStatusCode.OK], unwinds);
            spent += committed ? 1_000 : 0;
        }

        await AssertLedgerAsync(booked: 100_000 - spent, reserved: 0);
    }

    private static async Task<List<HttpStatusCode>> RunAsync(int count, Func<int, Task<HttpResponseMessage>> request)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, count).Select(async i =>
        {
            await start.Task;
            return (await request(i)).StatusCode;
        }).ToList();
        start.SetResult();
        return [.. await Task.WhenAll(tasks)];
    }
}
