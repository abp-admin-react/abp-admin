using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp.AspNetCore.Mvc.ApplicationConfigurations;
using Xunit;

namespace AbpAdmin.DataScopes;

public class DataScopeConfigurationContributorTests
{
    [Fact]
    public async Task All_rows_still_refresh_when_only_the_contact_scope_changes()
    {
        var id = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var provider = Substitute.For<ICurrentDataScopeProvider>();
        var state = new CurrentDataScopeState();
        await using var services = new ServiceCollection()
            .AddSingleton<ICurrentDataScopeState>(state)
            .AddSingleton(provider)
            .BuildServiceProvider();

        async Task<string> VersionAsync(params Guid[] units)
        {
            provider.GetEmployeeScopesAsync().Returns(new Dictionary<string, DataScopeSnapshot>
            {
                [EmployeeDirectoryPermissions.Query] = new(true, false, [], id),
                [EmployeeDirectoryPermissions.ViewContact] = new(false, false, units, id)
            });
            var configuration = new ApplicationConfigurationDto();
            await new DataScopeConfigurationContributor().ContributeAsync(new(services, configuration));
            return configuration.ExtraProperties["dataScopeVersion"].ShouldBeOfType<string>();
        }

        using var business = state.Change(new DataScopeSnapshot(true, false, [], id));
        var before = await VersionAsync(first, second);
        (await VersionAsync(second, first)).ShouldBe(before);
        (await VersionAsync(first)).ShouldNotBe(before);
    }
}
