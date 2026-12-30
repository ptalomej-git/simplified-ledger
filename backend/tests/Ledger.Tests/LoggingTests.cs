using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ledger.Tests;

public class LoggingTests : LedgerTest
{
    [Fact]
    public async Task Every_command_writes_one_line_with_its_outcome_and_queries_write_none()
    {
        await CreateAsync("TX", 1_000);
        await CreateAsync("TX", 1_000);
        await CommitAsync("TX");
        await UnwindAsync("TX");
        await PostRawAsync("{");
        await ListAsync();

        Assert.Equal(
            [
                "CreateSuspenseCommand succeeded: reference=TX amountMinor=1000 status=Suspense replay=False",
                "CreateSuspenseCommand succeeded: reference=TX amountMinor=1000 status=Suspense replay=True",
                "CommitSuspenseCommand succeeded: reference=TX amountMinor=1000 status=Committed replay=False",
                "UnwindSuspenseCommand rejected: reference=TX amountMinor=(null) code=already_closed",
                "CreateSuspenseCommand rejected: code=invalid_body"
            ],
            OperationLog.Select(line => line.Split(" traceId=")[0]));
        Assert.Equal(5, OperationLog.Select(line => line.Split(" traceId=")[1]).Distinct().Count());
    }

    [Fact]
    public async Task Rejection_can_be_found_in_the_log_by_the_trace_id_of_the_response()
    {
        var response = await CommitAsync("UNKNOWN");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.EndsWith($" traceId={await ReadTraceIdAsync(response)}", Assert.Single(OperationLog));
    }

    [Fact]
    public async Task Failed_command_is_logged_with_its_reference_and_the_trace_id_of_the_response()
    {
        await ExecuteSqlAsync("DROP TABLE ledger.suspenses");

        var response = await CreateAsync("TX", 1_000);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var traceId = await ReadTraceIdAsync(response);
        Assert.Equal(
            [
                $"CreateSuspenseCommand failed: reference=TX amountMinor=1000 error=PostgresException traceId={traceId}",
                $"Unexpected error: traceId={traceId}"
            ],
            OperationLog);
    }

    private static async Task<string> ReadTraceIdAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("traceId").GetString()!;
}
