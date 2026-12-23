using System;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Shouldly;

namespace AbpAdmin.Notifications;

public class PrincipalUserSeedContributor : IDataSeedContributor, ITransientDependency
{
    public static readonly Guid PrincipalUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly ICurrentTenant _currentTenant;
    private readonly IdentityUserManager _userManager;

    public PrincipalUserSeedContributor(ICurrentTenant currentTenant, IdentityUserManager userManager)
    {
        _currentTenant = currentTenant;
        _userManager = userManager;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        using (_currentTenant.Change(context?.TenantId))
        {
            if (_currentTenant.Id == null &&
                await _userManager.FindByIdAsync(PrincipalUserId.ToString()) == null)
            {
                var user = new IdentityUser(PrincipalUserId, "ut.principal", "ut.principal@sectest.local",
                    _currentTenant.Id);
                (await _userManager.CreateAsync(user, "Sectest!1234")).Succeeded.ShouldBe(true);
                (await _userManager.AddToRoleAsync(user, "admin")).Succeeded.ShouldBe(true);
            }
        }
    }
}
