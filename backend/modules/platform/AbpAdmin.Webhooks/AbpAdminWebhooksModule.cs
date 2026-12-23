using AbpAdmin.Data;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Webhooks.Delivery;
using AbpAdmin.Webhooks.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Json;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.VirtualFileSystem;

namespace AbpAdmin.Webhooks;

[DependsOn(
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAspNetCoreMvcModule),
    typeof(AbpAuthorizationModule),
    typeof(AbpLocalizationModule),
    typeof(AbpVirtualFileSystemModule),
    typeof(AbpJsonModule),
    typeof(AbpBackgroundJobsModule))]
public class AbpAdminWebhooksModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<WebhooksDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        var configuration = context.Services.GetConfiguration();
        var (historySchema, _) = AbpAdmin.EntityFrameworkCore.MigrationHistorySchemaResolver.Resolve(
            configuration.GetConnectionString(AbpAdminWebhooksConsts.ConnectionStringName)
            ?? string.Empty);
        Data.WebhooksDbSchemaMigrator.WebhooksHistorySchema = historySchema;
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure<WebhooksDbContext>(contextOptions =>
            {
                contextOptions.UseNpgsql(npgsql =>
                {
                    npgsql.MigrationsHistoryTable(AbpAdminWebhooksConsts.SchemaHistoryTable, historySchema);
                });
            });
        });

        context.Services.AddTransient<IAbpAdminDbSchemaMigrator, Data.WebhooksDbSchemaMigrator>();

        context.Services.AddWebhookDeliveryHttpClient();

        Configure<AbpAspNetCoreMvcOptions>(options =>
        {
            options.ConventionalControllers.Create(typeof(AbpAdminWebhooksModule).Assembly);
        });

        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<AbpAdminWebhooksModule>();
        });

        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Add<WebhooksResource>("en")
                .AddVirtualJson("/Localization/Webhooks");
        });
    }
}
