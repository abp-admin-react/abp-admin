using AbpAdmin.Biz.Template;
using AbpAdmin.Collection;
using AbpAdmin.Ledger;
using AbpAdmin.EntityFrameworkCore;
using AbpAdmin.Ordering;
using AbpAdmin.Webhooks;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.DistributedLocking;

namespace AbpAdmin.DbMigrator;

[DependsOn(
    typeof(AbpAutofacModule),
    typeof(AbpDistributedLockingModule),
    typeof(AbpAdminEntityFrameworkCoreModule),
    typeof(AbpAdminApplicationContractsModule),
    typeof(AbpAdminBizTemplateModule),
    typeof(AbpAdminWebhooksModule),
    typeof(AbpAdminCollectionModule),
    typeof(AbpAdminOrderingModule),
    typeof(AbpAdminLedgerModule),
    typeof(AbpAdmin.TokenGateway.AbpAdminTokenGatewayModule)
)]
public class AbpAdminDbMigratorModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Modules.DeploymentLockingConfiguration.Configure(context.Services, context.Services.GetConfiguration());
    }
}
