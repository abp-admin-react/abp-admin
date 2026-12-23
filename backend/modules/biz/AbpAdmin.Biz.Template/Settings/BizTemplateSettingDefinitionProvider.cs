using AbpAdmin.Biz.Template.Localization;
using AbpAdmin.Settings;
using EasyAbp.Abp.SettingUi;
using Volo.Abp.Localization;
using Volo.Abp.Settings;

namespace AbpAdmin.Biz.Template.Settings;

public class BizTemplateSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        context.Add(
            new SettingDefinition(
                BizTemplateSettings.Project.MaxProjectsPerUser,
                BizTemplateSettings.Project.DefaultMaxProjectsPerUser.ToString(),
                L("DisplayName:BizTemplate.Project.MaxProjectsPerUser"),
                L("Description:BizTemplate.Project.MaxProjectsPerUser"))
                .WithProviders(
                    GlobalSettingValueProvider.ProviderName,
                    DefaultValueSettingValueProvider.ProviderName)
                .WithUi(BizTemplateSettings.SettingUiGroup, group2: null, SettingUiConst.Components.Number));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<BizTemplateResource>(name);
    }
}
