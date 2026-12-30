using Mediator;

namespace Ledger.Cqrs;

/// <summary>Writes one line for every command, successful or rejected, so that no handler can forget to.</summary>
internal sealed class LoggingBehavior<TCommand, TResult>(ILogger<TCommand> logger) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ISuspenseCommand
    where TResult : CommandResult
{
    public async ValueTask<TResult> Handle(
        TCommand command, MessageHandlerDelegate<TCommand, TResult> next, CancellationToken cancellationToken)
    {
        var result = await next(command, cancellationToken);
        if (result.Error is null)
        {
            logger.LogInformation(
                "{Command} succeeded: reference={Reference} amountMinor={AmountMinor} status={Status} replay={Replay}",
                typeof(TCommand).Name, result.Suspense!.Reference, result.Suspense.AmountMinor,
                result.Suspense.Status, result.IsReplay);
        }
        else
        {
            logger.LogWarning(
                "{Command} rejected: reference={Reference} amountMinor={AmountMinor} code={Code}",
                typeof(TCommand).Name, Printable(command.Reference), command.AmountMinor, result.Error.Code);
        }

        return result;
    }

    // A rejected reference is untrusted text: keep it short and on one line.
    private static string? Printable(string? text) =>
        text is null ? null : new string(text.Take(64).Select(c => char.IsControl(c) ? '?' : c).ToArray());
}
