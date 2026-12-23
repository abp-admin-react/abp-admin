using AbpAdmin.Settings;
using EasyAbp.Abp.SettingUi;
using Volo.Abp.Settings;

namespace AbpAdmin;

public class SettingUiWriteScopeTestSettingProvider : SettingDefinitionProvider
{
    public const string DomainOnlyName = "AbpAdminTest.DomainOnly";
    public const string UiRegisteredName = "AbpAdminTest.UiRegistered";
    public const string GlobalUiName = "AbpAdminTest.GlobalUi";

    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(DomainOnlyName, "domain-default", isVisibleToClients: false)
                .WithProviders(GlobalSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName),

            new SettingDefinition(UiRegisteredName, "ui-default", isVisibleToClients: false)
                .WithUi(AbpAdminSettingUiConsts.Groups.Sms, "WriteScopeTest", SettingUiConst.Components.Text),

            new SettingDefinition(GlobalUiName, "global-default", isVisibleToClients: false)
                .WithProviders(GlobalSettingValueProvider.ProviderName, DefaultValueSettingValueProvider.ProviderName)
                .WithUi(AbpAdminSettingUiConsts.Groups.Sms, "WriteScopeTest", SettingUiConst.Components.Text));
    }
}
