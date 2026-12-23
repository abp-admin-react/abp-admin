using Volo.Abp.Account.Settings;
using Volo.Abp.Settings;

namespace AbpAdmin.Account;

public sealed class EmployeeRegistrationSettings : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        if (context.GetOrNull(AccountSettingNames.IsSelfRegistrationEnabled) is { } registration)
        {
            registration.DefaultValue = "false";
            registration.Providers.Clear();
            registration.Providers.Add(DefaultValueSettingValueProvider.ProviderName);
        }
    }
}
