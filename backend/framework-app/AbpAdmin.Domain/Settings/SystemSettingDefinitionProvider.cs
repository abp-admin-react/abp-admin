using AbpAdmin.Localization;
using EasyAbp.Abp.SettingUi;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace AbpAdmin.Settings;

public class SystemSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                AbpAdminSettings.System.SiteTitle,
                "AbpAdmin",
                L("DisplayName:AbpAdmin.SiteTitle"),
                L("Description:AbpAdmin.SiteTitle"))
                .WithUi(AbpAdminSettingUiConsts.Groups.System, "General", SettingUiConst.Components.Text),

            new SettingDefinition(
                AbpAdminSettings.System.MaintenanceMode,
                "false",
                L("DisplayName:AbpAdmin.MaintenanceMode"),
                L("Description:AbpAdmin.MaintenanceMode"))
                .WithUi(AbpAdminSettingUiConsts.Groups.System, "General", SettingUiConst.Components.Checkbox),

            new SettingDefinition(
                AbpAdminSettings.System.MaxPageSize,
                "50",
                L("DisplayName:AbpAdmin.MaxPageSize"),
                L("Description:AbpAdmin.MaxPageSize"))
                .WithUi(AbpAdminSettingUiConsts.Groups.System, "General", SettingUiConst.Components.Number),

            new SettingDefinition(
                AbpAdminSettings.System.DefaultTheme,
                "Light",
                L("DisplayName:AbpAdmin.DefaultTheme"),
                L("Description:AbpAdmin.DefaultTheme"))
                .WithUi(AbpAdminSettingUiConsts.Groups.System, "Appearance", SettingUiConst.Components.Select,
                    options: "|Light|Dark|Auto"),

            new SettingDefinition(
                AbpAdminSettings.System.WelcomeMessage,
                "Welcome to AbpAdmin!",
                L("DisplayName:AbpAdmin.WelcomeMessage"),
                L("Description:AbpAdmin.WelcomeMessage"))
                .WithUi(AbpAdminSettingUiConsts.Groups.System, "General", SettingUiConst.Components.Text)
        );

    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<AbpAdminResource>(name);
    }
}
