using Volo.Abp.Account;
using Volo.Abp.Localization;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.TenantManagement;
using EasyAbp.Abp.DataDictionary;
using EasyAbp.FileManagement;
using EasyAbp.Abp.SettingUi;
using EasyAbp.NotificationService;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminDomainSharedModule),
    typeof(AbpFeatureManagementApplicationContractsModule),
    typeof(AbpSettingManagementApplicationContractsModule),
    typeof(AbpIdentityApplicationContractsModule),
    typeof(AbpAccountApplicationContractsModule),
    typeof(AbpTenantManagementApplicationContractsModule),
    typeof(AbpPermissionManagementApplicationContractsModule),
    typeof(FileManagementApplicationContractsModule),
    typeof(AbpDataDictionaryApplicationContractsModule),
    typeof(AbpSettingUiApplicationContractsModule),
    typeof(NotificationServiceApplicationContractsModule)
)]
public class AbpAdminApplicationContractsModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        AbpAdminDtoExtensions.Configure();
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<Volo.Abp.Localization.AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<Volo.Abp.Account.Localization.AccountResource>()
                .AddVirtualJson("/Localization/AbpAdmin");
        });
    }
}
