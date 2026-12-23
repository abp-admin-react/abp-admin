using AbpAdmin.Collection.Contracts;
using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Ordering.Data;
using AbpAdmin.Ordering.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.Ordering;

[DependsOn(
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAdminCollectionContractsModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAuthorizationModule),
    typeof(AbpLocalizationModule),
    typeof(AbpVirtualFileSystemModule)
)]
public class AbpAdminOrderingModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<OrderingDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        var configuration = context.Services.GetConfiguration();
        var (historySchema, _) = AbpAdmin.EntityFrameworkCore.MigrationHistorySchemaResolver.Resolve(
            configuration.GetConnectionString(OrderingConsts.ConnectionStringName)
            ?? string.Empty);
        OrderingDbSchemaMigrator.HistorySchema = historySchema;
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<OrderingDbContext>(contextOptions =>
            {
                contextOptions.UseNpgsql(npgsql =>
                {
                    npgsql.MigrationsHistoryTable(OrderingConsts.SchemaHistoryTable, historySchema);
                });
            });
        });

        context.Services.AddTransient<IAbpAdminDbSchemaMigrator, OrderingDbSchemaMigrator>();

        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(AbpAdminOrderingModule).Assembly);
        });

        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<AbpAdminOrderingModule>();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<OrderingResource>("en")
                .AddVirtualJson("/Localization/Ordering");

        });

        Configure<Volo.Abp.Localization.ExceptionHandling.AbpExceptionLocalizationOptions>(options =>
        {
            options.MapCodeNamespace("AbpAdmin.Ordering", typeof(OrderingResource));
        });
    }
}
