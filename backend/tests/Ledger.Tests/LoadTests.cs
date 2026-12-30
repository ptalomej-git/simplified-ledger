using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Dapper;
using Npgsql;
using Xunit.Abstractions;

namespace Ledger.Tests;

/// <summary>Runs alone, after the other tests, so that they do not distort the timings.</summary>
[CollectionDefinition("Load", DisableParallelization = true)]
public class LoadCollection;

/// <summary>NFR-02, over real HTTP against the resource-limited test-api container.</summary>
[Collection("Load")]
public class LoadTests(ITestOutputHelper output)
{
    private const int Clients = 10;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<string, ConcurrentBag<double>> _timings = new();
    private readonly HttpClient _http = CreateClient();

    private sealed class Transaction(string reference, long amount, string fate)
    {
        public string Reference { get; } = reference;
        public long Amount { get; } = amount;
        public string Fate { get; set; } = fate;
        public string Status { get; set; } = "";
    }

    [Fact]
    public async Task Thousand_transactions_with_ten_clients_and_mixed_operations()
    {
        await ResetAsync();
        var seed = int.TryParse(Environment.GetEnvironmentVariable("LOAD_SEED"), out var given) ? given : Random.Shared.Next();
        output.WriteLine($"Seed: {seed} (set LOAD_SEED to repeat)");
        var random = new Random(seed);

        // At most 900 x 0.40 + 90 x 5.00 + 10 x 15.00 = 960 EUR, so no creation may run out of funds.
        var amounts = Enumerable.Range(0, 1_000)
            .Select(i => (long)(i < 900 ? random.Next(1, 41) : i < 990 ? random.Next(100, 501) : random.Next(500, 1_501)))
            .ToArray();
        random.Shuffle(amounts);
        var transactions = amounts.Select((amount, i) => new Transaction(
            $"LOAD-{i}", amount, random.NextDouble() switch { < 0.4 => "commit", < 0.7 => "unwind", _ => "" })).ToList();

        // Each transaction belongs to one client, so the right answer to every request is known in advance.
        await RunClientsAsync(random, transactions, async (own, clientRandom) =>
        {
            var created = new List<Transaction>();
            foreach (var transaction in own)
            {
                await CreateAsync(transaction, HttpStatusCode.Created);
                transaction.Status = "Suspense";
                created.Add(transaction);
                await SideRequestAsync(created, clientRandom);
                await CloseOneAsync(created, clientRandom);
            }

            while (await CloseOneAsync(created, clientRandom))
            {
            }
        });

        // Second pass on the full history: half of the open suspenses are closed now.
        await RunClientsAsync(random, transactions, async (own, clientRandom) =>
        {
            foreach (var transaction in own.Where(t => t.Status == "Suspense" && clientRandom.Next(2) == 0))
            {
                transaction.Fate = clientRandom.Next(2) == 0 ? "commit" : "unwind";
            }

            for (var i = 0; i < own.Count; i++)
            {
                await SideRequestAsync(own, clientRandom);
                await CloseOneAsync(own, clientRandom);
            }

            while (await CloseOneAsync(own, clientRandom))
            {
            }
        });

        await AssertFinalStateAsync(transactions);
        AssertTimings();
    }

    /// <summary>Stricter than NFR-02, which limits single requests: here all of them together have five seconds.</summary>
    [Fact]
    public async Task Thousand_creations_by_ten_clients_finish_within_five_seconds()
    {
        await ResetAsync();
        var transactions = SmallTransactions();

        var watch = Stopwatch.StartNew();
        await RunClientsAsync(new Random(1), transactions, async (own, _) =>
        {
            foreach (var transaction in own)
            {
                await CreateAsync(transaction, HttpStatusCode.Created);
            }
        });
        var total = watch.Elapsed;

        output.WriteLine($"1,000 creations by {Clients} clients: {total.TotalSeconds:F1} s");
        await AssertFinalStateAsync(transactions);
        Assert.True(total < Limit, $"All creations together took {total.TotalSeconds:F1} s.");
    }

    /// <summary>
    /// Beyond NFR-02: a burst of 1,000 requests, because no client waits for an answer before sending the next one.
    /// Most of them have to wait for a free database connection. With a pool larger than the number of connections
    /// PostgreSQL accepts, many were refused instead.
    /// </summary>
    [Fact]
    public async Task Ten_clients_sending_a_hundred_creations_each_at_once_all_succeed()
    {
        await ResetAsync();
        var transactions = SmallTransactions();

        var watch = Stopwatch.StartNew();
        await RunClientsAsync(new Random(1), transactions, async (own, _) =>
        {
            using var client = CreateClient();
            await Task.WhenAll(own.Select(transaction => CreateAsync(transaction, HttpStatusCode.Created, client)));
        });

        output.WriteLine($"{Clients} clients with 100 creations each at once: {watch.Elapsed.TotalSeconds:F1} s");
        await AssertFinalStateAsync(transactions);
    }

    /// <summary>Optional: see the README for how to run it. Not a requirement of the exercise.</summary>
    [Fact]
    [Trait("Category", "Million")]
    public async Task Million_recorded_transactions()
    {
        await ResetAsync();
        // Unwound transactions do not affect the balances, so this is a valid ledger state.
        await using (var connection = new NpgsqlConnection(LoadDatabase))
        {
            await connection.ExecuteAsync("""
                INSERT INTO ledger.suspenses (reference, amount, status, closed_at)
                SELECT 'OLD-' || i, 1 + i % 1000, 'Unwound', now() FROM generate_series(1, 1000000) i;
                ANALYZE ledger.suspenses;
                CHECKPOINT; -- Finish writing the seeded rows, so that only the requests are measured.
                """, commandTimeout: 300);
        }

        await RunClientsAsync(new Random(1), Enumerable.Range(0, 200).Select(i => new Transaction($"NEW-{i}", 1, "")).ToList(),
            async (own, clientRandom) =>
            {
                foreach (var transaction in own)
                {
                    await CreateAsync(transaction, HttpStatusCode.Created);
                    await SendAsync("close", HttpMethod.Post,
                        $"/api/suspenses/{transaction.Reference}/{(clientRandom.Next(2) == 0 ? "commit" : "unwind")}", HttpStatusCode.OK);
                    await SendAsync("ledger", HttpMethod.Get, "/api/ledger", HttpStatusCode.OK);
                    await SendAsync("first page", HttpMethod.Get, "/api/suspenses?limit=50", HttpStatusCode.OK);
                    await SendAsync("deep page", HttpMethod.Get,
                        $"/api/suspenses?limit=50&after=OLD-{clientRandom.Next(1, 1_000)}", HttpStatusCode.OK);
                }
            });
        AssertTimings();

        // Unlimited list: measured, but five seconds are not promised at this size.
        var watch = Stopwatch.StartNew();
        using var response = await _http.GetAsync("/api/suspenses", HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[81_920];
        long bytes = 0;
        for (int read; (read = await stream.ReadAsync(buffer)) > 0;)
        {
            bytes += read;
        }

        output.WriteLine($"Full list: {bytes / 1_048_576} MB in {watch.Elapsed.TotalSeconds:F1} s");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await ResetAsync();
    }

    /// <summary>A thousand open suspenses of one cent.</summary>
    private static List<Transaction> SmallTransactions() =>
        Enumerable.Range(0, 1_000).Select(i => new Transaction($"SMALL-{i}", 1, "") { Status = "Suspense" }).ToList();

    private async Task RunClientsAsync(
        Random random, List<Transaction> transactions, Func<List<Transaction>, Random, Task> client)
    {
        var seeds = Enumerable.Range(0, Clients).Select(_ => random.Next()).ToArray();
        await Task.WhenAll(Enumerable.Range(0, Clients).Select(c => Task.Run(() =>
            client(transactions.Where((_, i) => i % Clients == c).ToList(), new Random(seeds[c])))));
    }

    private async Task<bool> CloseOneAsync(List<Transaction> known, Random random)
    {
        var open = known.Where(t => t.Status == "Suspense" && t.Fate != "").ToList();
        if (open.Count == 0)
        {
            return false;
        }

        var transaction = open[random.Next(open.Count)];
        await SendAsync(transaction.Fate, HttpMethod.Post,
            $"/api/suspenses/{transaction.Reference}/{transaction.Fate}", HttpStatusCode.OK);
        transaction.Status = transaction.Fate == "commit" ? "Committed" : "Unwound";
        return true;
    }

    /// <summary>A read, a replay or a request that must be rejected; none of them changes the ledger.</summary>
    private async Task SideRequestAsync(List<Transaction> known, Random random)
    {
        var any = known[random.Next(known.Count)];
        var closed = known.Where(t => t.Status is "Committed" or "Unwound").ToList();
        var final = closed.Count > 0 ? closed[random.Next(closed.Count)] : null;
        switch (random.Next(8))
        {
            case 0:
                await SendAsync("ledger", HttpMethod.Get, "/api/ledger", HttpStatusCode.OK);
                break;
            case 1:
                await SendAsync("list", HttpMethod.Get, "/api/suspenses", HttpStatusCode.OK);
                break;
            case 2:
                await CreateAsync(any, HttpStatusCode.OK);
                break;
            case 3 when final is not null:
                await SendAsync("replayed close", HttpMethod.Post, $"/api/suspenses/{final.Reference}/{final.Fate}", HttpStatusCode.OK);
                break;
            case 4 when final is not null:
                await SendAsync("rejected close", HttpMethod.Post,
                    $"/api/suspenses/{final.Reference}/{(final.Fate == "commit" ? "unwind" : "commit")}", HttpStatusCode.Conflict);
                break;
            case 5:
                await CreateAsync(new Transaction(any.Reference, any.Amount + 1, ""), HttpStatusCode.Conflict);
                break;
            case 6:
                await SendAsync("unknown reference", HttpMethod.Post, "/api/suspenses/UNKNOWN/commit", HttpStatusCode.NotFound);
                break;
            default:
                await CreateAsync(new Transaction("INVALID", 0, ""), HttpStatusCode.BadRequest);
                break;
        }
    }

    private static HttpClient CreateClient() => new()
    {
        BaseAddress = new Uri(Environment.GetEnvironmentVariable("LOAD_API_URL") ?? "http://localhost:8080"),
        Timeout = TimeSpan.FromSeconds(30)
    };

    private Task CreateAsync(Transaction transaction, HttpStatusCode expected, HttpClient? client = null) =>
        SendAsync($"create -> {(int)expected}", HttpMethod.Post, "/api/suspenses", expected,
            JsonContent.Create(new { reference = transaction.Reference, amountMinor = transaction.Amount }), client);

    private async Task SendAsync(
        string kind, HttpMethod method, string path, HttpStatusCode expected, HttpContent? content = null,
        HttpClient? client = null)
    {
        var watch = Stopwatch.StartNew();
        using var response = await (client ?? _http).SendAsync(new HttpRequestMessage(method, path) { Content = content });
        _timings.GetOrAdd(kind, _ => []).Add(watch.Elapsed.TotalMilliseconds);
        Assert.True(expected == response.StatusCode, $"{kind} {path}: expected {expected}, got {response.StatusCode}");
    }

    private async Task AssertFinalStateAsync(List<Transaction> transactions)
    {
        var recorded = (await _http.GetFromJsonAsync<List<SuspenseResponse>>("/api/suspenses"))!;
        Assert.Equal(1_000, recorded.Count);
        Assert.Equal(
            transactions.Select(t => (t.Reference, t.Amount, t.Status)).Order(),
            recorded.Select(s => (s.Reference, s.AmountMinor, s.Status)).Order());

        var booked = 100_000 - transactions.Where(t => t.Status == "Committed").Sum(t => t.Amount);
        var reserved = transactions.Where(t => t.Status == "Suspense").Sum(t => t.Amount);
        Assert.Equal(
            new LedgerResponse("EUR", booked, reserved, booked - reserved),
            await _http.GetFromJsonAsync<LedgerResponse>("/api/ledger"));
    }

    private void AssertTimings()
    {
        output.WriteLine($"{"Request",-20}{"Count",8}{"p95 ms",10}{"Max ms",10}");
        var slow = new List<string>();
        foreach (var (kind, bag) in _timings.OrderBy(t => t.Key))
        {
            var sorted = bag.Order().ToArray();
            var p95 = sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1];
            output.WriteLine($"{kind,-20}{sorted.Length,8}{p95,10:F1}{sorted[^1],10:F1}");
            if (p95 >= Limit.TotalMilliseconds)
            {
                slow.Add(kind);
            }
        }

        Assert.Empty(slow);
    }

    private static string LoadDatabase =>
        $"{Environment.GetEnvironmentVariable("TEST_DB") ?? "Host=localhost;Username=ledger;Password=ledger"};Database=ledger_load";

    private static async Task ResetAsync()
    {
        await using var connection = new NpgsqlConnection(LoadDatabase);
        await connection.ExecuteAsync(
            "TRUNCATE ledger.suspenses RESTART IDENTITY; UPDATE ledger.ledger SET booked = 100000, reserved = 0;");
    }
}
