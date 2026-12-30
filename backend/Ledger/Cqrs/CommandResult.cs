using Microsoft.AspNetCore.Http.HttpResults;

namespace Ledger.Cqrs;

internal enum ErrorKind
{
    Invalid,
    NotFound,
    Conflict
}

internal sealed record Error(ErrorKind Kind, string Code, string Detail)
{
    public ProblemHttpResult ToHttp() => TypedResults.Problem(
        Detail,
        statusCode: Kind switch
        {
            ErrorKind.Invalid => StatusCodes.Status400BadRequest,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            _ => throw new InvalidOperationException($"Unexpected error kind {Kind}.")
        },
        extensions: new Dictionary<string, object?> { ["code"] = Code });
}

/// <summary>Either the transaction after a successful command, or the reason for a rejection.</summary>
internal sealed record CommandResult
{
    private CommandResult()
    {
    }

    public SuspenseResponse? Suspense { get; private init; }

    /// <summary>The command had already been carried out earlier, so nothing was changed now.</summary>
    public bool IsReplay { get; private init; }

    public Error? Error { get; private init; }

    public static CommandResult Done(SuspenseResponse suspense) => new() { Suspense = suspense };

    public static CommandResult Replay(SuspenseResponse suspense) => new() { Suspense = suspense, IsReplay = true };

    public static implicit operator CommandResult(Error error) => new() { Error = error };

    public IResult ToHttp(int doneStatusCode = StatusCodes.Status200OK) =>
        Error is not null
            ? Error.ToHttp()
            : Results.Json(Suspense, statusCode: IsReplay ? StatusCodes.Status200OK : doneStatusCode);
}
