using System.Net;

namespace Ledger.Tests;

public class DurabilityTests : LedgerTest
{
    [Fact]
    public async Task State_and_replays_survive_an_application_restart()
    {
        await CreateAsync("C", 1_000);
        await CreateAsync("U", 2_000);
        await CreateAsync("S", 3_000);
        await CommitAsync("C");
        await UnwindAsync("U");
        var before = await ListAsync();

        await RestartAppAsync();

        Assert.Equal(before, await ListAsync());
        Assert.Equal(HttpStatusCode.OK, (await CreateAsync("C", 1_000)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CommitAsync("C")).StatusCode);
        await AssertLedgerAsync(booked: 99_000, reserved: 3_000);
    }

    [Fact]
    public async Task Failure_in_the_middle_of_an_operation_changes_nothing()
    {
        await CreateAsync("TX", 1_000);
        // The balance is updated first, so this trigger fails each operation halfway.
        await ExecuteSqlAsync("""
            CREATE FUNCTION fail() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'secret detail'; END $$;
            CREATE TRIGGER fail BEFORE INSERT OR UPDATE ON ledger.suspenses FOR EACH ROW EXECUTE FUNCTION fail();
            """);

        foreach (var response in new[] { await CreateAsync("NEW", 500), await CommitAsync("TX"), await UnwindAsync("TX") })
        {
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.DoesNotContain("secret detail", await response.Content.ReadAsStringAsync());
        }

        Assert.Equal("TX", Assert.Single(await ListAsync()).Reference);
        await AssertLedgerAsync(booked: 100_000, reserved: 1_000);

        await ExecuteSqlAsync("DROP TRIGGER fail ON ledger.suspenses");
        Assert.Equal(HttpStatusCode.OK, (await CommitAsync("TX")).StatusCode);
        await AssertLedgerAsync(booked: 99_000, reserved: 0);
    }

    [Fact]
    public async Task Database_scripts_are_applied_once_and_never_again()
    {
        await CreateAsync("TX", 1_000);
        await CommitAsync("TX");

        await RestartAppAsync();

        Assert.Equal(["0001_initial_schema.sql", "0002_open_suspenses_index.sql"],
            await QuerySqlAsync("SELECT scriptname FROM ledger.schema_versions ORDER BY scriptname"));
        await AssertLedgerAsync(booked: 99_000, reserved: 0);
    }
}
