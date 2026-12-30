using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Ledger.Tests;

public class ValidationTests : LedgerTest
{
    public static TheoryData<string> InvalidBodies => new()
    {
        "",
        "null",
        "[]",
        "{",
        "{}",
        """{"reference":"A"}""",
        """{"amountMinor":100}""",
        """{"reference":null,"amountMinor":100}""",
        """{"reference":"A","amountMinor":null}""",
        """{"reference":"","amountMinor":100}""",
        """{"reference":"   ","amountMinor":100}""",
        """{"reference":" A","amountMinor":100}""",
        """{"reference":"A\n","amountMinor":100}""",
        """{"reference":"A/B","amountMinor":100}""",
        """{"reference":"..","amountMinor":100}""",
        """{"reference":42,"amountMinor":100}""",
        """{"reference":"A","amountMinor":0}""",
        """{"reference":"A","amountMinor":-1}""",
        """{"reference":"A","amountMinor":100.5}""",
        """{"reference":"A","amountMinor":"100"}""",
        """{"reference":"A","amountMinor":true}""",
        """{"reference":"A","amountMinor":9223372036854775808}""",
        """{"reference":"A","amountMinor":100,"amountMinor":200}""",
        $$"""{"reference":"{{new string('A', 65)}}","amountMinor":100}"""
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_creation_is_rejected_without_effect(string body)
    {
        var response = await PostRawAsync(body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        await AssertLedgerAsync(booked: 100_000, reserved: 0);
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task Largest_integer_is_valid_but_unaffordable()
    {
        Assert.Equal(HttpStatusCode.Conflict, (await CreateAsync("MAX", long.MaxValue)).StatusCode);
        await AssertLedgerAsync(booked: 100_000, reserved: 0);
    }

    [Fact]
    public async Task Longest_and_url_safe_references_work_end_to_end()
    {
        foreach (var reference in new[] { new string('A', 64), "a.b_c~d-1" })
        {
            Assert.Equal(HttpStatusCode.Created, (await CreateAsync(reference, 1)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await CommitAsync(reference)).StatusCode);
        }
    }

    [Theory]
    [InlineData("%20")]
    [InlineData("A%2FB")]
    [InlineData("A%07")]
    public async Task Invalid_reference_in_the_path_is_a_bad_request(string reference)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await CommitAsync(reference)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UnwindAsync(reference)).StatusCode);
    }

    [Fact]
    public async Task Rejection_explains_the_reason()
    {
        var problem = await (await CreateAsync("A", 100_001)).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("insufficient_funds", problem.GetProperty("code").GetString());
        Assert.Equal("The amount exceeds the available balance.", problem.GetProperty("detail").GetString());
    }
}
