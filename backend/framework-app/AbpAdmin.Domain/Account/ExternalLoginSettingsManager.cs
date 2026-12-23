using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Services;
using Volo.Abp.Settings;

namespace AbpAdmin.Account;

public class ExternalLoginSettingsManager : DomainService
{
    public const string SettingNamePrefix = "AbpAdmin.Account.ExternalLogin.";

    private readonly ISettingProvider _settingProvider;

    public ExternalLoginSettingsManager(ISettingProvider settingProvider)
    {
        _settingProvider = settingProvider;
    }

    public virtual async Task<ExternalLoginProviderSettings> GetProviderSettingsAsync(string scheme)
    {
        var enabled = await _settingProvider.GetOrNullAsync(BuildSettingName(scheme, "Enabled"));
        var clientId = await _settingProvider.GetOrNullAsync(BuildSettingName(scheme, "ClientId"));
        var clientSecret = await _settingProvider.GetOrNullAsync(BuildSettingName(scheme, "ClientSecret"));

        return new ExternalLoginProviderSettings(
            enabled?.Equals("true", StringComparison.OrdinalIgnoreCase) == true,
            clientId,
            clientSecret);
    }

    public static string BuildSettingName(string scheme, string suffix)
    {
        return $"{SettingNamePrefix}{scheme}.{suffix}";
    }
}

public class ExternalLoginProviderSettings
{
    public bool Enabled { get; }

    public string? ClientId { get; }

    public string? ClientSecret { get; }

    public ExternalLoginProviderSettings(bool enabled, string? clientId, string? clientSecret)
    {
        Enabled = enabled;
        ClientId = clientId;
        ClientSecret = clientSecret;
    }
}
