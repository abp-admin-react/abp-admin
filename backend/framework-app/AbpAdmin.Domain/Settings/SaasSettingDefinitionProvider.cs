using AbpAdmin.Localization;
using EasyAbp.Abp.SettingUi;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace AbpAdmin.Settings;

public class SaasSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                AbpAdminSettings.Saas.EnableTenantBasedConnectionStringManagement,
                "true",
                L("DisplayName:AbpAdmin.Saas.EnableTenantBasedConnectionStringManagement"),
                L("Description:AbpAdmin.Saas.EnableTenantBasedConnectionStringManagement"),
                isVisibleToClients: true)
                .WithUi(AbpAdminSettingUiConsts.Groups.Saas, group2: null, SettingUiConst.Components.Checkbox)
        );
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<AbpAdminResource>(name);
    }
}
