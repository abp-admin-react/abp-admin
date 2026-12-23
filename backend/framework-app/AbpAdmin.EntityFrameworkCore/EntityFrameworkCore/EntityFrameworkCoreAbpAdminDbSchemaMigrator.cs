using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using AbpAdmin.Data;
using Npgsql;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.EntityFrameworkCore;

public class EntityFrameworkCoreAbpAdminDbSchemaMigrator
    : IAbpAdminDbSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ICurrentTenant _currentTenant;

    public EntityFrameworkCoreAbpAdminDbSchemaMigrator(
        IServiceProvider serviceProvider,
        ICurrentTenant currentTenant)
    {
        _serviceProvider = serviceProvider;
        _currentTenant = currentTenant;
    }

    public async Task MigrateAsync()
    {

        var dbContext = _serviceProvider.GetRequiredService<AbpAdminDbContext>();
        var logger = _serviceProvider.GetRequiredService<ILogger<EntityFrameworkCoreAbpAdminDbSchemaMigrator>>();

        await PostgresStartupPreflight.EnsureConnectableAsync(
            (NpgsqlConnection)dbContext.Database.GetDbConnection(), logger);

        await EfCoreLegacySchemaBaseliner.StampIfNeededAsync(
            dbContext.Database.GetDbConnection(),
            logger,
            historyTableName: EfCoreLegacySchemaBaseliner.FrameworkHistoryTable,
            constraintName: "PK___EFMigrationsHistory",
            initialMigrationId: EfCoreLegacySchemaBaseliner.FrameworkInitialMigrationId,
            baselineProductVersion: "10.0.9",
            sentinelTableName: EfCoreLegacySchemaBaseliner.FrameworkSentinelTable);

        await dbContext.Database.MigrateAsync();

        if (_currentTenant.Id == null)
        {
            await QuartzTablesEnsurer.EnsureCreatedAsync(
                (NpgsqlConnection)dbContext.Database.GetDbConnection(), logger);
        }
    }

    public async Task<bool> HasPendingAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<AbpAdminDbContext>();
        return (await dbContext.Database.GetPendingMigrationsAsync()).Any();
    }
}
