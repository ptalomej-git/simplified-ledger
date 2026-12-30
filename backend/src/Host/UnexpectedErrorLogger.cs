using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;

namespace Host;

/// <summary>Logs an unexpected error in full, with the trace id that the client receives instead of the details.</summary>
internal sealed class UnexpectedErrorLogger(ILogger<UnexpectedErrorLogger> logger) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Unexpected error: traceId={TraceId}", Activity.Current?.Id ?? context.TraceIdentifier);
        return ValueTask.FromResult(false); // The response is still written by the standard handler.
    }
}
