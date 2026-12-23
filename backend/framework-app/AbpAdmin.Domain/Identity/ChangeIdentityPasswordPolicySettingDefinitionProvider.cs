using Volo.Abp.Identity.Settings;
using Volo.Abp.Settings;

namespace AbpAdmin.Identity;

public class ChangeIdentityPasswordPolicySettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        SetDefaultToFalse(context, IdentitySettingNames.Password.RequireNonAlphanumeric);
        SetDefaultToFalse(context, IdentitySettingNames.Password.RequireLowercase);
        SetDefaultToFalse(context, IdentitySettingNames.Password.RequireUppercase);
        SetDefaultToFalse(context, IdentitySettingNames.Password.RequireDigit);
    }

    private static void SetDefaultToFalse(ISettingDefinitionContext context, string settingName)
    {
        var setting = context.GetOrNull(settingName);
        if (setting != null)
        {
            setting.DefaultValue = false.ToString();
        }
    }
}
