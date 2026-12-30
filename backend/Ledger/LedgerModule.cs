using Ledger.Cqrs;
using Ledger.Features;
using Ledger.Infrastructure;

namespace Ledger;

/// <summary>The only public type of the module: everything a host needs to run it.</summary>
public static class LedgerModule
{
    public static IServiceCollection AddLedgerModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaginationOptions>()
            .Bind(configuration.GetSection("Pagination"))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(_ => new LedgerDatabase(
            configuration.GetConnectionString("Ledger")
            ?? throw new InvalidOperationException("The connection string 'Ledger' is missing.")));
        services.AddHostedService<DatabaseInitializer>();

        return services
            .AddCommand<CreateSuspense, CreateSuspenseHandler>()
            .AddCommand<CommitSuspense, CommitSuspenseHandler>()
            .AddCommand<UnwindSuspense, UnwindSuspenseHandler>()
            .AddQuery<GetLedger, LedgerResponse, GetLedgerHandler>()
            .AddQuery<ListSuspenses, SuspensePage?, ListSuspensesHandler>();
    }

    public static IEndpointRouteBuilder MapLedgerModule(this IEndpointRouteBuilder app)
    {
        app.MapCreateSuspense();
        app.MapCommitSuspense();
        app.MapUnwindSuspense();
        app.MapGetLedger();
        app.MapListSuspenses();
        return app;
    }
}
