using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Biz.Template.Data;

public class BizTemplateDbSchemaMigrator : IAbpAdminDbSchemaMigrator, ITransientDependency
{
    private readonly IServiceProvider _serviceProvider;

    public BizTemplateDbSchemaMigrator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task MigrateAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<BizTemplateDbContext>();

        await EfCoreLegacySchemaBaseliner.StampIfNeededAsync(
            dbContext.Database.GetDbConnection(),
            _serviceProvider.GetRequiredService<ILogger<BizTemplateDbSchemaMigrator>>(),
            historyTableName: BizTemplateConsts.SchemaHistoryTable,
            constraintName: "PK_" + BizTemplateConsts.SchemaHistoryTable,
            initialMigrationId: BizTemplateConsts.InitialMigrationId,
            baselineProductVersion: "10.0.9",
            sentinelTableName: "BizProjects");

        await dbContext.Database.MigrateAsync();
    }

    public async Task<bool> HasPendingAsync()
    {
        var dbContext = _serviceProvider.GetRequiredService<BizTemplateDbContext>();
        return (await dbContext.Database.GetPendingMigrationsAsync()).Any();
    }
}
