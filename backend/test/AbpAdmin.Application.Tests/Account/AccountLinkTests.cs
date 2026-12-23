using System;
using AbpAdmin.Identity;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.TenantManagement;
using Xunit;

namespace AbpAdmin.Account;

public abstract class AccountLinkTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAccountLinkAppService _accountLinkAppService;
    private readonly IdentityUserManager _userManager;
    private readonly TenantManager _tenantManager;
    private readonly ITenantRepository _tenantRepository;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;
    private readonly ICurrentTenant _currentTenant;

    private static int _userSequence;

    protected AccountLinkTests()
    {
        _accountLinkAppService = GetRequiredService<IAccountLinkAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _tenantManager = GetRequiredService<TenantManager>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    private async Task<IdentityUser> CreateTestUserAsync()
    {
        var seq = System.Threading.Interlocked.Increment(ref _userSequence);
        var user = new IdentityUser(Guid.NewGuid(), $"link-user-{seq}", $"link-user-{seq}@test.local");
        var result = await _userManager.CreateAsync(user, "Test@123456");
        result.Succeeded.ShouldBeTrue(string.Join("; ", result.Errors));
        await WithUnitOfWorkAsync(() => GetRequiredService<EmployeeRegistry>().EnrollAsync(user.Id));
        return user;
    }

    private IDisposable AsUser(IdentityUser user) =>
        ChangeTestUser(_currentPrincipalAccessor, user.Id, user.UserName, user.Email!);

    [Fact]
    public async Task LinkAsync_Creates_Link_And_Returns_Peer()
    {
        var me = await CreateTestUserAsync();
        var peer = await CreateTestUserAsync();

        using (AsUser(me))
        {
            var dto = await _accountLinkAppService.LinkAsync(
                new LinkAccountInput { UserNameOrEmail = peer.UserName, Password = "Test@123456" });

        dto.UserId.ShouldBe(peer.Id);
        dto.UserName.ShouldBe(peer.UserName);
        dto.LinkId.ShouldNotBe(Guid.Empty);

        var list = await _accountLinkAppService.GetListAsync();
        list.ShouldContain(x => x.UserId == peer.Id && x.LinkId == dto.LinkId);
        }
    }

    [Fact]
    public async Task LinkAsync_Cross_Tenant_Target_Is_Rejected_With_Unified_Error()
    {
        var tenantName = $"link-t1-{Guid.NewGuid():N}".Substring(0, 20);
        var tenantAdminName = $"tadmin-{Guid.NewGuid():N}".Substring(0, 16);
        var tenant = await _tenantManager.CreateAsync(tenantName);
        await WithUnitOfWorkAsync(async () => { await _tenantRepository.InsertAsync(tenant); });

        using (_currentTenant.Change(tenant.Id))
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var tenantUser = new IdentityUser(
                    Guid.NewGuid(), tenantAdminName,
                    $"tadmin-{Guid.NewGuid():N}@t.local", tenant.Id);
                (await _userManager.CreateAsync(tenantUser, "1q2w3E*")).Succeeded.ShouldBeTrue();
            });
        }

        var me = await CreateTestUserAsync();
        using (AsUser(me))
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _accountLinkAppService.LinkAsync(
                    new LinkAccountInput { UserNameOrEmail = tenantAdminName, Password = "1q2w3E*" }));

            exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountInvalidCredentials);

            var list = await _accountLinkAppService.GetListAsync();
            list.ShouldBeEmpty("跨租户目标不得建立关联");
        }
    }

    [Fact]
    public async Task LinkAsync_Self_Is_Rejected()
    {
        var me = await CreateTestUserAsync();
        using (AsUser(me))
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _accountLinkAppService.LinkAsync(
                    new LinkAccountInput { UserNameOrEmail = me.UserName, Password = "Test@123456" }));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountSelfNotAllowed);
        }
    }

    [Fact]
    public async Task LinkAsync_Duplicate_Is_Rejected()
    {
        var me = await CreateTestUserAsync();
        var peer = await CreateTestUserAsync();

        using (AsUser(me))
        {
            await _accountLinkAppService.LinkAsync(
                new LinkAccountInput { UserNameOrEmail = peer.UserName, Password = "Test@123456" });

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _accountLinkAppService.LinkAsync(
                    new LinkAccountInput { UserNameOrEmail = peer.UserName, Password = "Test@123456" }));

            exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountAlreadyLinked);
        }
    }

    [Fact]
    public async Task LinkAsync_Wrong_Password_Counts_Toward_Target_Lockout()
    {
        var me = await CreateTestUserAsync();
        var peer = await CreateTestUserAsync();
        await _userManager.SetLockoutEnabledAsync(peer, true);

        using (AsUser(me))
        {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var exception = await Should.ThrowAsync<BusinessException>(
                () => _accountLinkAppService.LinkAsync(
                    new LinkAccountInput { UserNameOrEmail = peer.UserName, Password = "Wrong@123" }));
            exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountInvalidCredentials);
        }
        }

        var refreshed = await _userManager.GetByIdAsync(peer.Id);
        (await _userManager.IsLockedOutAsync(refreshed)).ShouldBeTrue("错误密码必须计入目标账号锁定（防跨账号爆破）");
    }

    [Fact]
    public async Task LinkAsync_Unknown_And_Disabled_Targets_Share_Error_Code()
    {
        var me = await CreateTestUserAsync();
        var disabled = await CreateTestUserAsync();
        disabled.SetIsActive(false);
        (await _userManager.UpdateAsync(disabled)).Succeeded.ShouldBeTrue();

        using (AsUser(me))
        {
        var unknownException = await Should.ThrowAsync<BusinessException>(
            () => _accountLinkAppService.LinkAsync(
                new LinkAccountInput { UserNameOrEmail = $"ghost-{Guid.NewGuid():N}@test.local", Password = "Whatever@1" }));

        var disabledException = await Should.ThrowAsync<BusinessException>(
            () => _accountLinkAppService.LinkAsync(
                new LinkAccountInput { UserNameOrEmail = disabled.UserName, Password = "Whatever@1" }));

        unknownException.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountInvalidCredentials);
        disabledException.Code.ShouldBe(unknownException.Code, "未知与停用不得区分（防枚举）");
        }
    }

    [Fact]
    public async Task DeleteAsync_Link_Of_Other_User_Throws_NotFound()
    {
        var me = await CreateTestUserAsync();
        var peer = await CreateTestUserAsync();

        using (AsUser(me))
        {
            var dto = await _accountLinkAppService.LinkAsync(
                new LinkAccountInput { UserNameOrEmail = peer.UserName, Password = "Test@123456" });

            var stranger = await CreateTestUserAsync();
            using (AsUser(stranger))
            {
                var exception = await Should.ThrowAsync<BusinessException>(
                    () => _accountLinkAppService.DeleteAsync(dto.LinkId));
                exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.LinkedAccountNotFound);
            }

            var list = await _accountLinkAppService.GetListAsync();
            list.ShouldContain(x => x.LinkId == dto.LinkId);
        }
    }
}
