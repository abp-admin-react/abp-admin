using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.Data;

namespace AbpAdmin.Controllers;

public class SignalRApplicationConfigurationContributor : IApplicationConfigurationContributor
{
    public Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        var configuration = context.ServiceProvider.GetRequiredService<IConfiguration>();

        context.ApplicationConfiguration.SetProperty(
            "signalr",
            new
            {
                enabled = configuration.GetValue("SignalR:Enabled", true)
            });

        return Task.CompletedTask;
    }
}
