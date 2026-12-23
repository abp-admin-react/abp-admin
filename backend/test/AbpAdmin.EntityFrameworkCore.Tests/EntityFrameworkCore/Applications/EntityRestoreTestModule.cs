using Volo.Abp.Auditing;
using Volo.Abp.Modularity;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[DependsOn(typeof(AbpAdminEntityFrameworkCoreTestModule))]
public class EntityRestoreTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpAuditingOptions>(options =>
        {
            options.IsEnabled = true;
            options.EntityHistorySelectors.AddAllEntities();
        });
    }
}
