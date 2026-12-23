using Localization.Resources.AbpUi;
using AbpAdmin.Controllers;
using AbpAdmin.Localization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Account;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.SettingManagement;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement.HttpApi;
using Volo.Abp.Localization;
using Volo.Abp.TenantManagement;
using EasyAbp.FileManagement;
using EasyAbp.Abp.SettingUi;
using EasyAbp.NotificationService;

namespace AbpAdmin;

[DependsOn(
    typeof(AbpAdminApplicationContractsModule),
    typeof(AbpPermissionManagementHttpApiModule),
    typeof(AbpSettingManagementHttpApiModule),
    typeof(AbpAccountHttpApiModule),
    typeof(AbpIdentityHttpApiModule),
    typeof(AbpTenantManagementHttpApiModule),
    typeof(AbpFeatureManagementHttpApiModule),
    typeof(FileManagementHttpApiModule),
    typeof(AbpSettingUiHttpApiModule),
    typeof(NotificationServiceHttpApiModule)
    )]
public class AbpAdminHttpApiModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        ConfigureLocalization();

        Configure<Volo.Abp.AspNetCore.ExceptionHandling.AbpExceptionHttpStatusCodeOptions>(options =>
        {
            options.Map(AbpAdminDomainErrorCodes.Identity.RolePermissionTargetChanged, System.Net.HttpStatusCode.Conflict);
            options.Map(AbpAdminDomainErrorCodes.Identity.RolePermissionNameAmbiguous, System.Net.HttpStatusCode.Conflict);
            options.Map(AbpAdminDomainErrorCodes.Identity.RolePermissionIdRequired, System.Net.HttpStatusCode.BadRequest);
            options.Map(AbpAdminDomainErrorCodes.Identity.RoleHasUsers, System.Net.HttpStatusCode.Conflict);
            options.Map(AbpAdminDomainErrorCodes.Identity.RoleHasDepartments, System.Net.HttpStatusCode.Conflict);
            options.Map(AbpAdminDomainErrorCodes.Menus.MenuInvalidParent, System.Net.HttpStatusCode.BadRequest);
            options.Map(AbpAdminDomainErrorCodes.Menus.MenuInvalidButtons, System.Net.HttpStatusCode.BadRequest);
            options.Map(Modules.DeploymentModuleErrorCodes.Disabled, System.Net.HttpStatusCode.Conflict);
            options.Map(Modules.DeploymentModuleErrorCodes.VersionConflict, System.Net.HttpStatusCode.Conflict);
            options.Map(Modules.DeploymentModuleErrorCodes.DependencyBlocked, System.Net.HttpStatusCode.Conflict);
        });

        Configure<MvcOptions>(options =>
        {
            options.Conventions.Add(new HttpApi.ClientErrors.ClientErrorAudienceConvention());
        });

        Configure<AbpApplicationConfigurationOptions>(options =>
        {
            options.Contributors.Add(new HttpApi.ClientErrors.Localization.PublicLocalizationApplicationConfigurationContributor());
            options.Contributors.Add(new DataDictionaryTagTypesApplicationConfigurationContributor());
            options.Contributors.Add(new DeploymentModulesApplicationConfigurationContributor());
            options.Contributors.Add(new AnonymousSettingTrimApplicationConfigurationContributor());
        });
    }

    private void ConfigureLocalization()
    {
        Configure<AbpLocalizationOptions>(options =>
        {
            options.Resources
                .Get<AbpAdminResource>()
                .AddBaseTypes(
                    typeof(AbpUiResource)
                );
        });
    }
}
