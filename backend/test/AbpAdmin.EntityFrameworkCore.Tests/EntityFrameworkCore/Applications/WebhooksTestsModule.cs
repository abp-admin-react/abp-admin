using AbpAdmin.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Auditing;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[DependsOn(
    typeof(AbpAdminEntityFrameworkCoreTestModule),
    typeof(AbpAdminWebhooksModule))]
public class WebhooksTestsModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpAuditingOptions>(options => options.EntityHistorySelectors.AddAllEntities());

        var database = AbpAdminTestPg.GetDatabase(typeof(WebhooksTestsModule).Assembly);
        database.MigrateOnce("WebhooksDbContext", () =>
        {
            using var dbContext = new WebhooksDbContext(
                new DbContextOptionsBuilder<WebhooksDbContext>()
                    .UseNpgsql(database.ConnectionString, npgsql =>
                    {
                        npgsql.MigrationsHistoryTable(AbpAdminWebhooksConsts.SchemaHistoryTable);
                    })
                    .Options);
            dbContext.Database.Migrate();
        });

        context.Services.AddSingleton<HttpStubs.RecordingWebhookDeliveryHandler>();
        context.Services.AddHttpClient(AbpAdmin.Webhooks.Delivery.WebhookDeliveryHttpClientExtensions.ClientName)
            .ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<HttpStubs.RecordingWebhookDeliveryHandler>());
    }
}
