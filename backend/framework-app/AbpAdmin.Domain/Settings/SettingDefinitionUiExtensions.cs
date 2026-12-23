using EasyAbp.Abp.SettingUi;
using Volo.Abp.Settings;

namespace AbpAdmin.Settings;

public static class SettingDefinitionUiExtensions
{
    public static SettingDefinition WithUi(
        this SettingDefinition definition,
        string group1,
        string? group2,
        string type,
        string? options = null)
    {
        definition
            .WithProperty(SettingUiConst.Group1, group1);

        if (group2 != null)
        {
            definition.WithProperty(SettingUiConst.Group2, group2);
        }

        definition.WithProperty(SettingUiConst.Type, type);

        if (options != null)
        {
            definition.WithProperty(SettingUiConst.Options, options);
        }

        return definition;
    }
}
