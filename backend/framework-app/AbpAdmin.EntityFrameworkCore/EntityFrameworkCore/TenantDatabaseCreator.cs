using System;
using System.Threading.Tasks;
using AbpAdmin.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.EntityFrameworkCore;

public class TenantDatabaseCreator : ITenantDatabaseCreator, ITransientDependency
{
    public ILogger<TenantDatabaseCreator> Logger { get; set; } = NullLogger<TenantDatabaseCreator>.Instance;

    public async Task CreateIfNotExistsAsync(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseName = builder.Database;
        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new ArgumentException("PostgreSQL tenant connection string is missing 'Database'.");
        }

        builder.Database = "postgres";

        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();

        await using var existsCommand = connection.CreateCommand();
        existsCommand.CommandText = "SELECT 1 FROM pg_database WHERE datname = $1";
        existsCommand.Parameters.AddWithValue(databaseName);
        if (await existsCommand.ExecuteScalarAsync() != null)
        {
            Logger.LogDebug("Tenant database {DatabaseName} already exists, skipping creation.", databaseName);
            return;
        }

        await using var createCommand = connection.CreateCommand();
        using var identifiers = new NpgsqlCommandBuilder();
        createCommand.CommandText = $"CREATE DATABASE {identifiers.QuoteIdentifier(databaseName)}";
        await createCommand.ExecuteNonQueryAsync();

        Logger.LogInformation("Tenant database {DatabaseName} created.", databaseName);
    }
}
