using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;

namespace AbpAdmin.HttpApi.ClientErrors.Localization;

public sealed class PublicLocalizationApplicationConfigurationContributor : IApplicationConfigurationContributor
{
    public Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        var filter = context.ServiceProvider.GetRequiredService<PublicLocalizationViewFilter>();
        filter.FilterConfiguration(context.ApplicationConfiguration);
        return Task.CompletedTask;
    }
}
