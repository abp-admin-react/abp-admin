using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.Data;
using Volo.Abp.Users;

namespace AbpAdmin.Identity;

public sealed class EmployeeConfigurationContributor : IApplicationConfigurationContributor
{
    public async Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        var user = context.ServiceProvider.GetRequiredService<ICurrentUser>();
        if (user.Id is not { } id) return;
        var direct = EmployeeSessionGuard.IsDirectSignIn(user);
        var isBuiltIn = await context.ServiceProvider.GetRequiredService<EmployeeRegistry>().IsBuiltInAsync(id);
        context.ApplicationConfiguration.SetProperty("employeeSession", new { direct, isBuiltIn });
    }
}
