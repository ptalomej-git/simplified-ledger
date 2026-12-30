using System.Collections.Concurrent;
using System.Net;
using Dapper;
using Npgsql;

namespace Ledger.Tests;

/// <summary>NFR-01. Runs alone, because it crashes the PostgreSQL server that all tests share.</summary>
[Collection("Exclusive")]
public class RecoveryTests : LedgerTest
{
    [Fact]
    public async Task Database_crash_during_writes_loses_no_acknowledged_operation()
    {
        var acknowledged = new ConcurrentBag<string>();
        var failed = new ConcurrentBag<string>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var clients = Enumerable.Range(0, 10).Select(client => Task.Run(async () =>
        {
            for (var i = 0; !stop.IsCancellationRequested; i++)
            {
                var reference = $"TX-{client}-{i}";
                var response = await CreateAsync(reference, 1);
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    acknowledged.Add(reference);
                }
                else
                {
                    Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                    failed.Add(reference);
                    await Task.Delay(50);
                }
            }
        })).ToList();

        await WaitUntilAsync(() => Task.FromResult(acknowledged.Count >= 100));
        await CrashDatabaseAsync();
        await WaitUntilAsync(async () => (await Client.GetAsync("/api/ledger")).IsSuccessStatusCode);
        await stop.CancelAsync();
        await Task.WhenAll(clients);

        Assert.NotEmpty(failed); // Otherwise the crash did not interrupt anything.
        var recorded = (await ListAsync()).Select(s => s.Reference).ToHashSet();
        Assert.Empty(acknowledged.Except(recorded));
        await AssertLedgerAsync(booked: 100_000, reserved: recorded.Count);

        // A client without an answer cannot know whether its operation was recorded, so it sends the same one again.
        foreach (var reference in failed)
        {
            await ReadAsync(await CreateAsync(reference, 1),
                recorded.Contains(reference) ? HttpStatusCode.OK : HttpStatusCode.Created);
        }

        Assert.Equal(acknowledged.Concat(failed).Order(), (await ListAsync()).Select(s => s.Reference).Order());
        await AssertLedgerAsync(booked: 100_000, reserved: acknowledged.Count + failed.Count);
    }

    /// <summary>
    /// Kills the server process of this connection. PostgreSQL then drops all connections and recovers from its
    /// write-ahead log, as after a crash of the whole server.
    /// </summary>
    private async Task CrashDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection($"{ConnectionString};Pooling=false");
        await Assert.ThrowsAnyAsync<NpgsqlException>(() =>
            connection.ExecuteAsync("COPY (SELECT 1) TO PROGRAM 'kill -9 $PPID'"));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        while (!await condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
