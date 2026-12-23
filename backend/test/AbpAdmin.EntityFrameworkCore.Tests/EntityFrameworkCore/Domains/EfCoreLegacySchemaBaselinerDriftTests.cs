using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Domains;

public class EfCoreLegacySchemaBaselinerDriftTests : AbpAdminApplicationTestBase<AbpAdminEntityFrameworkCoreTestModule>
{
    [Fact]
    public async Task Framework_Initial_Migration_Id_Constant_Matches_Migrations_Assembly()
    {
        var dbContext = GetRequiredService<AbpAdminDbContext>();
        var migrations = dbContext.Database.GetMigrations();

        migrations.ShouldNotBeEmpty();
        migrations.Min().ShouldBe(EfCoreLegacySchemaBaseliner.FrameworkInitialMigrationId);
    }

    [Fact]
    public async Task Baseline_Quotes_Identifiers_And_Stamps_The_Current_Schema_Once()
    {
        await using var connection = new NpgsqlConnection(AbpAdminTestPg.ContainerConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var setup = new NpgsqlCommand("""
            CREATE TEMP TABLE "Legacy""Users" (id int);
            SET LOCAL search_path TO pg_temp;
            """, connection);
        await setup.ExecuteNonQueryAsync();

        Task StampAsync(string version) => EfCoreLegacySchemaBaseliner.StampIfNeededAsync(
            connection, NullLogger.Instance, "Module\"History", "PK_Module\"History", "Initial", version, "Legacy\"Users");

        await StampAsync("1.0");
        await StampAsync("2.0");

        await using var query = new NpgsqlCommand("""
            SELECT h."MigrationId", h."ProductVersion", c.conname
            FROM "Module""History" h
            JOIN pg_constraint c ON c.conrelid = h.tableoid AND c.contype = 'p'
            """, connection);
        await using var rows = await query.ExecuteReaderAsync();
        (await rows.ReadAsync()).ShouldBeTrue();
        rows.GetString(0).ShouldBe("Initial");
        rows.GetString(1).ShouldBe("1.0");
        rows.GetString(2).ShouldBe("PK_Module\"History");
        (await rows.ReadAsync()).ShouldBeFalse();
    }
}
