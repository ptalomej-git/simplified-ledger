using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ledger.Tests;

public class OperationTests : LedgerTest
{
    [Fact]
    public async Task Fresh_ledger_matches_the_contract_exactly()
    {
        Assert.Equal(
            """{"currency":"EUR","bookedMinor":100000,"reservedMinor":0,"availableMinor":100000}""",
            await Client.GetStringAsync("/api/ledger"));
        Assert.Equal("[]", await Client.GetStringAsync("/api/suspenses"));
    }

    [Fact]
    public async Task Suspense_reserves_money()
    {
        var response = await CreateAsync("TX-001", 20_000);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("TX-001", json.GetProperty("reference").GetString());
        Assert.Equal(20_000, json.GetProperty("amountMinor").GetInt64());
        Assert.Equal("Suspense", json.GetProperty("status").GetString());
        await AssertLedgerAsync(booked: 100_000, reserved: 20_000);
    }

    [Fact]
    public async Task Unwind_restores_the_available_balance()
    {
        await CreateAsync("TX-001", 20_000);

        var unwound = await ReadAsync(await UnwindAsync("TX-001"), HttpStatusCode.OK);

        Assert.Equal("Unwound", unwound.Status);
        Assert.Equal(20_000, unwound.AmountMinor);
        await AssertLedgerAsync(booked: 100_000, reserved: 0);
    }

    [Fact]
    public async Task Commit_spends_the_reserved_money()
    {
        await CreateAsync("TX-001", 20_000);

        var committed = await ReadAsync(await CommitAsync("TX-001"), HttpStatusCode.OK);

        Assert.Equal("Committed", committed.Status);
        await AssertLedgerAsync(booked: 80_000, reserved: 0);
    }

    [Fact]
    public async Task History_keeps_every_transaction_newest_first()
    {
        await CreateAsync("A", 100);
        await CreateAsync("B", 200);
        await CreateAsync("C", 300);
        await CommitAsync("A");
        await UnwindAsync("B");

        Assert.Equal(
            [("C", 300L, "Suspense"), ("B", 200L, "Unwound"), ("A", 100L, "Committed")],
            (await ListAsync()).Select(s => (s.Reference, s.AmountMinor, s.Status)));
    }

    [Fact]
    public async Task Whole_balance_can_be_reserved_but_not_one_cent_more()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await CreateAsync("TOO-MUCH", 100_001)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync("ALL", 100_000)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CreateAsync("ONE-CENT", 1)).StatusCode);

        await AssertLedgerAsync(booked: 100_000, reserved: 100_000);
        Assert.Equal("ALL", Assert.Single(await ListAsync()).Reference);
    }

    [Theory]
    [InlineData("none", "Suspense", 100_000, 100_000)]
    [InlineData("commit", "Committed", 0, 0)]
    [InlineData("unwind", "Unwound", 100_000, 0)]
    public async Task Creation_replay_returns_the_current_state(string close, string status, long booked, long reserved)
    {
        // The whole balance is used, so a replay must not be mistaken for a new, unaffordable suspense.
        await CreateAsync("TX-001", 100_000);
        if (close != "none")
        {
            await Client.PostAsync($"/api/suspenses/TX-001/{close}", null);
        }

        var replay = await ReadAsync(await CreateAsync("TX-001", 100_000), HttpStatusCode.OK);

        Assert.Equal(status, replay.Status);
        await AssertLedgerAsync(booked, reserved);
    }

    [Fact]
    public async Task Repeated_commit_and_unwind_have_no_further_effect()
    {
        await CreateAsync("C", 1_000);
        await CreateAsync("U", 2_000);
        var committed = await ReadAsync(await CommitAsync("C"), HttpStatusCode.OK);
        var unwound = await ReadAsync(await UnwindAsync("U"), HttpStatusCode.OK);

        Assert.Equal(committed, await ReadAsync(await CommitAsync("C"), HttpStatusCode.OK));
        Assert.Equal(unwound, await ReadAsync(await UnwindAsync("U"), HttpStatusCode.OK));
        await AssertLedgerAsync(booked: 99_000, reserved: 0);
    }

    [Fact]
    public async Task Reference_cannot_be_reused_with_another_amount()
    {
        await CreateAsync("TX-001", 1_000);

        Assert.Equal(HttpStatusCode.Conflict, (await CreateAsync("TX-001", 1_001)).StatusCode);
        await AssertLedgerAsync(booked: 100_000, reserved: 1_000);
    }

    [Fact]
    public async Task Final_state_cannot_be_changed()
    {
        await CreateAsync("C", 1_000);
        await CreateAsync("U", 2_000);
        await CommitAsync("C");
        await UnwindAsync("U");

        Assert.Equal(HttpStatusCode.Conflict, (await UnwindAsync("C")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await CommitAsync("U")).StatusCode);
        await AssertLedgerAsync(booked: 99_000, reserved: 0);
    }

    [Fact]
    public async Task Unknown_reference_is_not_found()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await CommitAsync("NOPE")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UnwindAsync("NOPE")).StatusCode);
        await AssertLedgerAsync(booked: 100_000, reserved: 0);
    }

    [Fact]
    public async Task References_differ_by_case()
    {
        await CreateAsync("tx", 100);
        await CreateAsync("TX", 200);

        await CommitAsync("TX");

        Assert.Equal([("TX", "Committed"), ("tx", "Suspense")], (await ListAsync()).Select(s => (s.Reference, s.Status)));
    }
}
