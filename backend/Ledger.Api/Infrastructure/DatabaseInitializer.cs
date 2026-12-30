using Dapper;
using Npgsql;

namespace Ledger.Api.Infrastructure;

public static class DatabaseInitializer
{
    public static async Task RunAsync(NpgsqlDataSource dataSource)
    {
        await using var stream = typeof(DatabaseInitializer).Assembly.GetManifestResourceStream("schema.sql")!;
        using var reader = new StreamReader(stream);
        var schema = await reader.ReadToEndAsync();

        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(schema, transaction: transaction);
        await transaction.CommitAsync();
    }
}
