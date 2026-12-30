using System.Diagnostics;
using Mediator;

namespace Ledger.Cqrs;

/// <summary>
/// Writes one line for every command, whether it succeeded, was rejected or failed, so that no handler can forget to.
/// The trace id is the one the client receives in an error response.
/// </summary>
internal sealed class LoggingBehavior<TCommand, TResult>(ILogger<TCommand> logger) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ISuspenseCommand
    where TResult : CommandResult
{
    public async ValueTask<TResult> Handle(
        TCommand command, MessageHandlerDelegate<TCommand, TResult> next, CancellationToken cancellationToken)
    {
        TResult result;
        try
        {
            result = await next(command, cancellationToken);
        }
        catch (Exception exception)
        {
            // The exception itself is logged where it is handled, with the same trace id.
            logger.LogError(
                "{Command} failed: reference={Reference} amountMinor={AmountMinor} error={Error} traceId={TraceId}",
                typeof(TCommand).Name, Printable(command.Reference), command.AmountMinor, exception.GetType().Name,
                Activity.Current?.Id);
            throw;
        }

        if (result.Error is null)
        {
            logger.LogInformation(
                "{Command} succeeded: reference={Reference} amountMinor={AmountMinor} status={Status} replay={Replay} traceId={TraceId}",
                typeof(TCommand).Name, result.Suspense!.Reference, result.Suspense.AmountMinor,
                result.Suspense.Status, result.IsReplay, Activity.Current?.Id);
        }
        else
        {
            logger.LogWarning(
                "{Command} rejected: reference={Reference} amountMinor={AmountMinor} code={Code} traceId={TraceId}",
                typeof(TCommand).Name, Printable(command.Reference), command.AmountMinor, result.Error.Code,
                Activity.Current?.Id);
        }

        return result;
    }

    // An unchecked reference is untrusted text: keep it short and on one line.
    private static string? Printable(string? text) =>
        text is null ? null : new string(text.Take(64).Select(c => char.IsControl(c) ? '?' : c).ToArray());
}
