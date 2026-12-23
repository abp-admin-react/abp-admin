using System.Threading.Tasks;
using AbpAdmin.Gdpr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.Data;

namespace AbpAdmin.Controllers;

public class CookieConsentApplicationConfigurationContributor : IApplicationConfigurationContributor
{
    public Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        var options = context.ServiceProvider
            .GetRequiredService<IOptions<AbpAdminCookieConsentOptions>>().Value;

        context.ApplicationConfiguration.SetProperty(
            "cookieConsent",
            new
            {
                isEnabled = options.IsEnabled,
                cookiePolicyUrl = options.CookiePolicyUrl,
                privacyPolicyUrl = options.PrivacyPolicyUrl,
                expirationDays = options.Expiration.TotalDays
            });

        return Task.CompletedTask;
    }
}
