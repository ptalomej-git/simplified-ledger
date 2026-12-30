using Dapper;
using DbUp;

namespace Ledger.Infrastructure;

/// <summary>
/// Applies the scripts from the Migrations folder that this database has not seen yet, in the order of their names.
/// It runs in the "starting" phase, that is before the server accepts requests.
/// A script that has been released must never be edited: add the next one instead.
/// </summary>
internal sealed class DatabaseMigrator(LedgerDatabase database, ILogger<DatabaseMigrator> logger) : IHostedLifecycleService
{
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        // Held while the scripts run, so that two instances never migrate at the same time.
        await using var guard = await database.OpenConnectionAsync(cancellationToken);
        await guard.ExecuteAsync("SELECT pg_advisory_lock(4242)");
        try
        {
            // The module keeps its tables in its own schema; other modules must not use them.
            // It is created here because DbUp puts its history table there before it runs the first script.
            await guard.ExecuteAsync("CREATE SCHEMA IF NOT EXISTS ledger");

            var result = DeployChanges.To
                .PostgresqlDatabase(database.ConnectionString)
                .WithScriptsEmbeddedInAssembly(typeof(DatabaseMigrator).Assembly)
                .JournalToPostgresqlTable("ledger", "schema_versions")
                .WithVariablesDisabled()
                .WithTransaction()
                .LogToNowhere()
                .Build()
                .PerformUpgrade();
            if (!result.Successful)
            {
                throw new InvalidOperationException($"Database script {result.ErrorScript?.Name} failed.", result.Error);
            }

            logger.LogInformation("Database is up to date; scripts applied now: {Scripts}",
                string.Join(", ", result.Scripts.Select(script => script.Name)) is { Length: > 0 } names ? names : "none");
        }
        finally
        {
            await guard.ExecuteAsync("SELECT pg_advisory_unlock(4242)");
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
