namespace Ledger.Cqrs;

/// <summary>Changes the ledger. Its values are unchecked client input; the handler validates them.</summary>
internal interface ICommand
{
    string? Reference { get; }

    long? AmountMinor => null;
}

internal interface ICommandHandler<in TCommand> where TCommand : ICommand
{
    // No cancellation token on purpose: an operation that has started runs to its end.
    Task<CommandResult> HandleAsync(TCommand command);
}

/// <summary>Reads the ledger and never changes it.</summary>
internal interface IQueryHandler<in TQuery, TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken);
}

internal static class HandlerRegistration
{
    /// <summary>Registers a command handler together with the operation log around it.</summary>
    public static IServiceCollection AddCommand<TCommand, THandler>(this IServiceCollection services)
        where TCommand : ICommand
        where THandler : class, ICommandHandler<TCommand> =>
        services
            .AddSingleton<THandler>()
            .AddSingleton<ICommandHandler<TCommand>>(provider => new LoggingCommandHandler<TCommand>(
                provider.GetRequiredService<THandler>(), provider.GetRequiredService<ILogger<TCommand>>()));

    public static IServiceCollection AddQuery<TQuery, TResult, THandler>(this IServiceCollection services)
        where THandler : class, IQueryHandler<TQuery, TResult> =>
        services.AddSingleton<IQueryHandler<TQuery, TResult>, THandler>();
}
