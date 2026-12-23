using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace AbpAdmin.Account;

public abstract class EmailEnumerationTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAccountProAppService _accountProAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ISettingManager _settingManager;
    private readonly RecordingEmailSender _emailSender;

    private static int _userSequence;

    protected EmailEnumerationTests()
    {
        _accountProAppService = GetRequiredService<IAccountProAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _emailSender = (RecordingEmailSender)GetRequiredService<Volo.Abp.Emailing.IEmailSender>();
    }

    [Fact]
    public async Task Unknown_email_gets_same_response_shape_and_no_email_sent()
    {
        _emailSender.Clear();

        await _accountProAppService.SendPasswordlessLoginCodeAsync(
            new SendPasswordlessLoginCodeInput { Email = $"ghost-{Guid.NewGuid():N}@nowhere.local" });

        _emailSender.SentMessages.ShouldBeEmpty("对未知邮箱不得调用邮件服务");
    }

    [Fact]
    public async Task Confirmed_email_without_employee_admission_cannot_receive_a_login_code()
    {
        _emailSender.Clear();
        var email = $"pending-{Guid.NewGuid():N}@test.local";
        var user = new IdentityUser(Guid.NewGuid(), "pending-" + Guid.NewGuid().ToString("N"), email);
        user.SetEmailConfirmed(true);
        (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        await _accountProAppService.SendPasswordlessLoginCodeAsync(
            new SendPasswordlessLoginCodeInput { Email = email });
        _emailSender.SentMessages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Known_email_gets_same_response_shape_and_email_sent()
    {
        _emailSender.Clear();
        var email = $"known-{Guid.NewGuid():N}@test.local";
        var userName = $"enum-user-{System.Threading.Interlocked.Increment(ref _userSequence)}";
        var user = new IdentityUser(Guid.NewGuid(), userName, email);
        user.SetEmailConfirmed(true);
        var result = await _userManager.CreateAsync(user, "Test@123456");
        result.Succeeded.ShouldBeTrue();
        await WithUnitOfWorkAsync(() => GetRequiredService<AbpAdmin.Identity.EmployeeRegistry>().EnrollAsync(user.Id));

        await _accountProAppService.SendPasswordlessLoginCodeAsync(
            new SendPasswordlessLoginCodeInput { Email = email });

        _emailSender.SentMessages.Count.ShouldBe(1, "对存在邮箱应发送一封邮件");
        _emailSender.SentMessages[0].To.ShouldBe(email);
    }

    [Fact]
    public async Task Unconfirmed_email_gets_silent_response_and_no_passwordless_email()
    {
        _emailSender.Clear();
        var email = $"unconfirmed-{Guid.NewGuid():N}@test.local";
        var userName = $"enum-user-{System.Threading.Interlocked.Increment(ref _userSequence)}";
        var user = new IdentityUser(Guid.NewGuid(), userName, email);
        var result = await _userManager.CreateAsync(user, "Test@123456");
        result.Succeeded.ShouldBeTrue();
        await WithUnitOfWorkAsync(() => GetRequiredService<AbpAdmin.Identity.EmployeeRegistry>().EnrollAsync(user.Id));

        await _accountProAppService.SendPasswordlessLoginCodeAsync(
            new SendPasswordlessLoginCodeInput { Email = email });

        _emailSender.SentMessages.ShouldBeEmpty("未确认邮箱不得发送无密码登录凭据");
    }

    [Fact]
    public async Task Unknown_email_confirmation_code_also_sends_nothing()
    {
        _emailSender.Clear();

        await _accountProAppService.SendEmailConfirmationCodeAsync(
            new SendEmailConfirmationCodeInput { Email = $"ghost-{Guid.NewGuid():N}@nowhere.local" });

        _emailSender.SentMessages.ShouldBeEmpty("对未知邮箱不得调用邮件服务");
    }

    [Fact]
    public async Task Disabled_prevention_reveals_unknown_email()
    {
        await _settingManager.SetGlobalAsync("AbpAdmin.Account.PreventEmailEnumeration", "false");
        try
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(
                () => _accountProAppService.SendPasswordlessLoginCodeAsync(
                    new SendPasswordlessLoginCodeInput { Email = $"ghost-{Guid.NewGuid():N}@nowhere.local" }));

            exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.EmailNotRegistered);
        }
        finally
        {
            await _settingManager.SetGlobalAsync("AbpAdmin.Account.PreventEmailEnumeration", "true");
        }
    }
}
