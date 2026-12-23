using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.Account;

public abstract class AccountProTwoFactorTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAccountProAppService _accountProAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentPrincipalAccessor _currentPrincipalAccessor;

    private static int _userSequence;

    protected AccountProTwoFactorTests()
    {
        _accountProAppService = GetRequiredService<IAccountProAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _currentPrincipalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
    }

    private async Task<IdentityUser> CreateConfirmedUserAsync()
    {
        var seq = System.Threading.Interlocked.Increment(ref _userSequence);
        var user = new IdentityUser(Guid.NewGuid(), $"tf-user-{seq}", $"tf-user-{seq}@test.local");
        (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        user.SetEmailConfirmed(true);
        (await _userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        return user;
    }

    private IDisposable AsUser(IdentityUser user) =>
        ChangeTestUser(_currentPrincipalAccessor, user.Id, user.UserName, user.Email!, emailVerified: true);

    [Fact]
    public async Task Enable_Without_Code_Still_Succeeds()
    {
        var user = await CreateConfirmedUserAsync();
        using (AsUser(user))
        {
            await _accountProAppService.SetTwoFactorEnabledAsync(new SetTwoFactorEnabledInput { Enabled = true });

            var refreshed = await _userManager.GetByIdAsync(user.Id);
            refreshed.TwoFactorEnabled.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task Disable_Without_Code_Throws_And_Keeps_Enabled()
    {
        var user = await CreateConfirmedUserAsync();
        using (AsUser(user))
        {
            await _accountProAppService.SetTwoFactorEnabledAsync(new SetTwoFactorEnabledInput { Enabled = true });

            var exception = await Should.ThrowAsync<BusinessException>(
                () => _accountProAppService.SetTwoFactorEnabledAsync(
                    new SetTwoFactorEnabledInput { Enabled = false, Code = null }));

            exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidTwoFactorCode);

            var refreshed = await _userManager.GetByIdAsync(user.Id);
            refreshed.TwoFactorEnabled.ShouldBeTrue("验码失败/未提供时不得关闭保护");
        }
    }

    [Fact]
    public async Task Disable_With_Valid_Email_Code_Disables()
    {
        var user = await CreateConfirmedUserAsync();
        using (AsUser(user))
        {
            await _accountProAppService.SetTwoFactorEnabledAsync(new SetTwoFactorEnabledInput { Enabled = true });

            var fresh = await _userManager.GetByIdAsync(user.Id);
            var code = await _userManager.GenerateTwoFactorTokenAsync(fresh, "Email");
            code.ShouldNotBeNullOrWhiteSpace();

            await _accountProAppService.SetTwoFactorEnabledAsync(
                new SetTwoFactorEnabledInput { Enabled = false, Code = code });

            var refreshed = await _userManager.GetByIdAsync(user.Id);
            refreshed.TwoFactorEnabled.ShouldBeFalse();
        }
    }
}
