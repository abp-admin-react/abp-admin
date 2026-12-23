using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;

namespace AbpAdmin.EntityFrameworkCore;

public class QuartzTablesEnsurerTests
{
    [RequiresHostDatabaseFact]
    public async Task EnsureCreated_Is_Idempotent_And_Creates_All_Quartz_Tables()
    {
        var connectionString = RequiresHostDatabaseFactAttribute.TryResolveOverride();
        connectionString.ShouldNotBeNull();

        await using var connection = new NpgsqlConnection(connectionString);
        await QuartzTablesEnsurer.EnsureCreatedAsync(connection, NullLogger.Instance);
        await QuartzTablesEnsurer.EnsureCreatedAsync(connection, NullLogger.Instance);

        await using var count = connection.CreateCommand();
        count.CommandText = """
            SELECT COUNT(*) FROM pg_tables
            WHERE schemaname = 'public' AND tablename LIKE 'qrtz_%'
            """;
        var tableCount = (long)(await count.ExecuteScalarAsync())!;

        tableCount.ShouldBe(11);
    }
}
