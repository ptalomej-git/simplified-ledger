using System.Net;
using System.Net.Http.Json;
using System.Text;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Ledger.Tests;

/// <summary>Gives every test its own API instance on its own fresh PostgreSQL database.</summary>
public abstract class LedgerTest : IAsyncLifetime
{
    protected const int MaxPageSize = 5;

    private static readonly string Server =
        Environment.GetEnvironmentVariable("TEST_DB") ?? "Host=localhost;Username=ledger;Password=ledger";

    private readonly string _database = $"test_{Guid.NewGuid():N}";
    private readonly OperationLogProvider _operationLog = new();
    private WebApplicationFactory<Program> _app = null!;

    protected HttpClient Client { get; private set; } = null!;

    protected IEnumerable<string> OperationLog => _operationLog.Lines;

    protected string ConnectionString => $"{Server};Database={_database};Maximum Pool Size=20";

    public async Task InitializeAsync()
    {
        await ExecuteAsync($"{Server};Database=postgres;Pooling=false", $"CREATE DATABASE {_database}");
        StartApp();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        await ExecuteAsync($"{Server};Database=postgres;Pooling=false", $"DROP DATABASE IF EXISTS {_database} WITH (FORCE)");
    }

    protected async Task RestartAppAsync()
    {
        await _app.DisposeAsync();
        StartApp();
    }

    protected Task ExecuteSqlAsync(string sql) => ExecuteAsync($"{ConnectionString};Pooling=false", sql);

    protected async Task<IEnumerable<string>> QuerySqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection($"{ConnectionString};Pooling=false");
        return await connection.QueryAsync<string>(sql);
    }

    protected Task<HttpResponseMessage> CreateAsync(string reference, long amount) =>
        Client.PostAsJsonAsync("/api/suspenses", new { reference, amountMinor = amount });

    protected Task<HttpResponseMessage> PostRawAsync(string body) =>
        Client.PostAsync("/api/suspenses", new StringContent(body, Encoding.UTF8, "application/json"));

    protected Task<HttpResponseMessage> CommitAsync(string reference) =>
        Client.PostAsync($"/api/suspenses/{reference}/commit", null);

    protected Task<HttpResponseMessage> UnwindAsync(string reference) =>
        Client.PostAsync($"/api/suspenses/{reference}/unwind", null);

    protected async Task<List<SuspenseResponse>> ListAsync(string query = "") =>
        (await Client.GetFromJsonAsync<List<SuspenseResponse>>($"/api/suspenses{query}"))!;

    protected static async Task<SuspenseResponse> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SuspenseResponse>())!;
    }

    /// <summary>Checks the balances, and that they agree with the recorded transactions.</summary>
    protected async Task AssertLedgerAsync(long booked, long reserved)
    {
        var ledger = await Client.GetFromJsonAsync<LedgerResponse>("/api/ledger");
        Assert.Equal(new LedgerResponse("EUR", booked, reserved, booked - reserved), ledger);

        var suspenses = await ListAsync();
        Assert.Equal(reserved, suspenses.Where(s => s.Status == "Suspense").Sum(s => s.AmountMinor));
        Assert.Equal(booked, 100_000 - suspenses.Where(s => s.Status == "Committed").Sum(s => s.AmountMinor));
    }

    private void StartApp()
    {
        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseSetting("ConnectionStrings:Ledger", ConnectionString)
            .ConfigureLogging(logging => logging.AddProvider(_operationLog))
            .UseSetting("Ledger:Pagination:MaxPageSize", MaxPageSize.ToString()));
        Client = _app.CreateClient();
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.ExecuteAsync(sql);
    }
}
