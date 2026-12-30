using Host;
using Ledger;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<UnexpectedErrorLogger>();
builder.Services.AddLedgerModule(builder.Configuration);

var app = builder.Build();

// The client gets only a status and a generic text; UnexpectedErrorLogger writes the details to the log.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    SuppressDiagnosticsCallback = _ => true, // Already logged.
    StatusCodeSelector = exception => exception switch
    {
        BadHttpRequestException bad => bad.StatusCode,
        PostgresException { IsTransient: false } => StatusCodes.Status500InternalServerError,
        NpgsqlException or TimeoutException => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    }
});
app.UseStatusCodePages();
app.MapLedgerModule();

await app.RunAsync();

public partial class Program;
