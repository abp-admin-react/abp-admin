using AbpAdmin.Settings;
using Volo.Abp.Modularity;
using Volo.Abp.Settings;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications.Settings;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreSettingUiWriteScopeTests : SettingUiWriteScopeTests<EfCoreSettingUiWriteScopeTestModule>
{
}

[DependsOn(typeof(AbpAdminEntityFrameworkCoreTestModule))]
public class EfCoreSettingUiWriteScopeTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpSettingOptions>(options =>
        {
            options.DefinitionProviders.Add<SettingUiWriteScopeTestSettingProvider>();
        });
    }
}
