using Ledger.Api;
using Ledger.Api.Cqrs;
using Ledger.Api.Features;
using Ledger.Api.Infrastructure;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);
builder.Services.AddOptions<PaginationOptions>()
    .BindConfiguration("Pagination")
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(services =>
    NpgsqlDataSource.Create(services.GetRequiredService<IConfiguration>().GetConnectionString("Ledger")!));
builder.Services
    .AddCommand<CreateSuspense, CreateSuspenseHandler>()
    .AddCommand<CommitSuspense, CommitSuspenseHandler>()
    .AddCommand<UnwindSuspense, UnwindSuspenseHandler>()
    .AddQuery<GetLedger, LedgerResponse, GetLedgerHandler>()
    .AddQuery<ListSuspenses, SuspensePage?, ListSuspensesHandler>();

var app = builder.Build();

// Unexpected errors are logged in full; the client gets only a status and a generic text.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception switch
    {
        BadHttpRequestException bad => bad.StatusCode,
        PostgresException { IsTransient: false } => StatusCodes.Status500InternalServerError,
        NpgsqlException or TimeoutException => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    }
});
app.UseStatusCodePages();

app.MapCreateSuspense();
app.MapCommitSuspense();
app.MapUnwindSuspense();
app.MapGetLedger();
app.MapListSuspenses();

await DatabaseInitializer.RunAsync(app.Services.GetRequiredService<NpgsqlDataSource>());
await app.RunAsync();

public partial class Program;
