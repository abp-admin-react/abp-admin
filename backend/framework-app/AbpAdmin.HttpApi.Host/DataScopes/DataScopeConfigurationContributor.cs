using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Volo.Abp.Data;

namespace AbpAdmin.DataScopes;

public sealed class DataScopeConfigurationContributor : IApplicationConfigurationContributor
{
    public async Task ContributeAsync(ApplicationConfigurationContributorContext context)
    {
        var scope = context.ServiceProvider.GetRequiredService<ICurrentDataScopeState>();
        if (!scope.UserId.HasValue) return;

        var employee = await context.ServiceProvider.GetRequiredService<ICurrentDataScopeProvider>().GetEmployeeScopesAsync();
        var ranges = new Dictionary<string, DataScopeSnapshot>(employee)
        {
            ["Business"] = new(scope.IsAll, scope.SelfOnly, scope.OrganizationUnitIds, scope.UserId)
        };
        context.ApplicationConfiguration.SetProperty("dataScopeVersion", EmployeeDirectory.ScopeVersion(ranges));
    }
}
