using Ledger.Cqrs;
using Ledger.Features.CommitSuspense;
using Ledger.Features.CreateSuspense;
using Ledger.Features.GetLedger;
using Ledger.Features.ListSuspenses;
using Ledger.Features.UnwindSuspense;
using Ledger.Infrastructure;
using Mediator;

namespace Ledger;

/// <summary>The only public type of the module: everything a host needs to run it.</summary>
public static class LedgerModule
{
    public static IServiceCollection AddLedgerModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PaginationOptions>()
            .Bind(configuration.GetSection("Ledger:Pagination"))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(_ => new LedgerDatabase(
            configuration.GetConnectionString("Ledger")
            ?? throw new InvalidOperationException("The connection string 'Ledger' is missing.")));
        services.AddHostedService<DatabaseMigrator>();

        // Generated at build time: finds the handlers in this project and wraps the commands in the operation log.
        return services.AddMediator((MediatorOptions options) =>
        {
            options.ServiceLifetime = ServiceLifetime.Singleton;
            options.GenerateTypesAsInternal = true;
            options.Assemblies = [typeof(LedgerModule)];
            options.PipelineBehaviors = [typeof(LoggingBehavior<,>)];
        });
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
