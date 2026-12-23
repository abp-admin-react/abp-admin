using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Ordering.Data;

public class OrderingDbSchemaMigrator : IAbpAdminDbSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public OrderingDbSchemaMigrator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<OrderingDbContext>();
        await EnsureHistoryTableAsync(dbContext);
        await dbContext.Database.MigrateAsync();
    }

    public async Task<bool> HasPendingAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<OrderingDbContext>();
        return (await dbContext.Database.GetPendingMigrationsAsync()).Any();
    }

    private static async Task EnsureHistoryTableAsync(OrderingDbContext dbContext)
    {
        var db = dbContext.Database.GetDbConnection();
        var opened = false;
        if (db.State != System.Data.ConnectionState.Open)
        {
            await db.OpenAsync();
            opened = true;
        }

        try
        {
            await using var cmd = db.CreateCommand();
            cmd.CommandText = $"""
                CREATE TABLE IF NOT EXISTS "{HistorySchema}"."{OrderingConsts.SchemaHistoryTable}" (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    CONSTRAINT "PK_{OrderingConsts.SchemaHistoryTable}" PRIMARY KEY ("MigrationId")
                );
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            if (opened)
            {
                await db.CloseAsync();
            }
        }
    }

    public static string HistorySchema { get; set; } = AbpAdmin.EntityFrameworkCore.MigrationHistorySchemaResolver.DefaultSchema;
}
