using System;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Account;

public abstract class ImpersonationTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private static readonly Guid AdminUserId = Guid.Parse("2e701e62-0953-4dd3-910b-dc6cc93ccb0d");

    private readonly ImpersonationManager _impersonationManager;
    private readonly IAccountProAppService _accountProAppService;
    private readonly IdentityUserManager _userManager;
    private readonly IdentityRoleManager _roleManager;
    private readonly TenantManager _tenantManager;
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    private static int _userSequence;

    protected ImpersonationTests()
    {
        _impersonationManager = GetRequiredService<ImpersonationManager>();
        _accountProAppService = GetRequiredService<IAccountProAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _roleManager = GetRequiredService<IdentityRoleManager>();
        _tenantManager = GetRequiredService<TenantManager>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private async Task<IdentityUser> CreateTestUserAsync()
    {
        var seq = System.Threading.Interlocked.Increment(ref _userSequence);
        var user = new IdentityUser(Guid.NewGuid(), $"imp-user-{seq}", $"imp-user-{seq}@test.local");
        var result = await _userManager.CreateAsync(user, "Test@123456");
        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors));
        return user;
    }

    private async Task<Guid> CreateTenantWithAdminAsync(string name, string adminEmail)
    {
        var tenant = await _tenantManager.CreateAsync(name);
        await WithUnitOfWorkAsync(async () =>
        {
            await _tenantRepository.InsertAsync(tenant);
        });

        using (_currentTenant.Change(tenant.Id))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var adminRole = new IdentityRole(Guid.NewGuid(), "admin", tenant.Id)
                {
                    IsStatic = true,
                    IsPublic = true
                };
                (await _roleManager.CreateAsync(adminRole)).Succeeded.ShouldBeTrue();

                var adminUser = new IdentityUser(Guid.NewGuid(), "admin", adminEmail, tenant.Id);
                (await _userManager.CreateAsync(adminUser, "1q2w3E*")).Succeeded.ShouldBeTrue();
                (await _userManager.AddToRoleAsync(adminUser, "admin")).Succeeded.ShouldBeTrue();
                await GetRequiredService<EmployeeRegistry>().EnsureBuiltInAsync(adminRole, "admin", wasCreated: true);
            });
        }

        return tenant.Id;
    }

    [Fact]
    public async Task User_impersonation_target_carries_impersonator_claims()
    {
        var targetUser = await CreateTestUserAsync();

        var target = await _impersonationManager.CreateUserImpersonationAsync(targetUser.Id);

        target.User.Id.ShouldBe(targetUser.Id);
        target.ImpersonatorClaims.ShouldContain(c =>
            c.Type == AbpClaimTypes.ImpersonatorUserId && c.Value == AdminUserId.ToString());
        target.ImpersonatorClaims.ShouldNotContain(c => c.Type == AbpClaimTypes.ImpersonatorTenantId);
    }

    [Fact]
    public async Task User_impersonation_rejects_unknown_target()
    {
        var exception = await Assert.ThrowsAsync<Volo.Abp.BusinessException>(
            () => _impersonationManager.CreateUserImpersonationAsync(Guid.NewGuid()));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
    }

    [Fact]
    public async Task Tenant_impersonation_resolves_tenant_admin_and_carries_claims()
    {
        var tenantId = await CreateTenantWithAdminAsync($"imp-tenant-{Guid.NewGuid():N}".Substring(0, 20), "admin@imp-tenant.test");

        ImpersonationTarget? target = null;
        using (var scope = ServiceProvider.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<Volo.Abp.Uow.IUnitOfWorkManager>();
            using (var uow = uowManager.Begin(new Volo.Abp.Uow.AbpUnitOfWorkOptions(), requiresNew: true))
            {
                target = await _impersonationManager.CreateTenantImpersonationAsync(tenantId);
                await uow.CompleteAsync();
            }
        }

        target.ShouldNotBeNull();
        target!.User.Email.ShouldBe("admin@imp-tenant.test");
        target.User.TenantId.ShouldBe(tenantId);
        target.ImpersonatorClaims.ShouldContain(c =>
            c.Type == AbpClaimTypes.ImpersonatorUserId && c.Value == AdminUserId.ToString());
    }

    [Fact]
    public async Task Tenant_impersonation_rejects_unknown_tenant()
    {
        var exception = await Assert.ThrowsAsync<Volo.Abp.BusinessException>(
            () => _impersonationManager.CreateTenantImpersonationAsync(Guid.NewGuid()));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.ImpersonationTenantNotFound);
    }

    [Fact]
    public async Task Back_to_my_account_resolves_original_user()
    {
        var adminUser = await _userManager.FindByNameAsync("superadmin");
        adminUser.ShouldNotBeNull();

        var impersonatedPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, Guid.NewGuid().ToString()),
            new Claim(AbpClaimTypes.UserName, "impersonated-user"),
            new Claim(AbpClaimTypes.ImpersonatorUserId, adminUser!.Id.ToString())
        }));

        using (_currentPrincipalAccessor.Change(impersonatedPrincipal))
        {
            var originalUser = await _impersonationManager.GetImpersonatorUserOrThrowAsync();

            originalUser.Id.ShouldBe(adminUser.Id);
            originalUser.UserName.ShouldBe("superadmin");
        }
    }

    [Fact]
    public async Task Back_to_my_account_without_impersonator_claims_is_rejected()
    {
        await Assert.ThrowsAsync<AbpAuthorizationException>(
            () => _impersonationManager.GetImpersonatorUserOrThrowAsync());

        await Assert.ThrowsAsync<AbpAuthorizationException>(
            () => _accountProAppService.BackToMyAccountAsync());
    }
}
