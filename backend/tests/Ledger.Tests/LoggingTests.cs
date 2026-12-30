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
            OperationLog);
    }
}
