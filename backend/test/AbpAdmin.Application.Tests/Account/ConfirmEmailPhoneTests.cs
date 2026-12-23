using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Account;

public abstract class ConfirmEmailPhoneTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IAccountProAppService _accountProAppService;
    private readonly IdentityUserManager _userManager;

    private static int _userSequence;

    protected ConfirmEmailPhoneTests()
    {
        _accountProAppService = GetRequiredService<IAccountProAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
    }

    private async Task<IdentityUser> CreateUserAsync(string prefix)
    {
        var userName = prefix + System.Threading.Interlocked.Increment(ref _userSequence) + "-" + Guid.NewGuid().ToString("N")[..6];
        var user = new IdentityUser(Guid.NewGuid(), userName, userName + "@test.local");
        (await _userManager.CreateAsync(user, "Test@123456")).Succeeded.ShouldBeTrue();
        return user;
    }

    [Fact]
    public async Task ConfirmEmail_Unknown_Email_And_Wrong_Code_Should_Return_Same_Error()
    {
        var user = await CreateUserAsync("ce-");

        var unknown = await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmEmailAsync(new ConfirmEmailInput
            {
                Email = $"ghost-{Guid.NewGuid():N}@nowhere.local",
                Code = "wrong-code"
            }));
        unknown.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidEmailConfirmationCode);

        var wrongCode = await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmEmailAsync(new ConfirmEmailInput
            {
                Email = user.Email!,
                Code = "wrong-code"
            }));
        wrongCode.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidEmailConfirmationCode);

        var reloaded = await _userManager.FindByEmailAsync(user.Email!);
        reloaded.ShouldNotBeNull();
        reloaded!.EmailConfirmed.ShouldBeFalse();
    }

    [Fact]
    public async Task ConfirmEmail_Valid_Code_Should_Confirm()
    {
        var user = await CreateUserAsync("ce-ok-");
        var emailSender = (RecordingEmailSender)GetRequiredService<Volo.Abp.Emailing.IEmailSender>();
        emailSender.Clear();

        await _accountProAppService.SendEmailConfirmationCodeAsync(
            new SendEmailConfirmationCodeInput { Email = user.Email! });

        var sent = emailSender.SentMessages.ShouldHaveSingleItem();
        sent.To.ShouldBe(user.Email);
        var code = System.Text.RegularExpressions.Regex.Match(sent.Body ?? string.Empty, @"\d{6}").Value;
        code.Length.ShouldBe(6, "确认码必须是 6 位数字（前端输入框口径）");

        await _accountProAppService.ConfirmEmailAsync(new ConfirmEmailInput { Email = user.Email!, Code = code });

        var reloaded = await _userManager.FindByEmailAsync(user.Email!);
        reloaded.ShouldNotBeNull();
        reloaded!.EmailConfirmed.ShouldBeTrue();
    }

    [Fact]
    public async Task ConfirmEmail_Code_Is_One_Time_Whatever_Right_Or_Wrong()
    {
        var user = await CreateUserAsync("ce-once-");
        var emailSender = (RecordingEmailSender)GetRequiredService<Volo.Abp.Emailing.IEmailSender>();
        emailSender.Clear();

        await _accountProAppService.SendEmailConfirmationCodeAsync(
            new SendEmailConfirmationCodeInput { Email = user.Email! });
        var code = System.Text.RegularExpressions.Regex.Match(
            emailSender.SentMessages[0].Body ?? string.Empty, @"\d{6}").Value;

        var mutatedLastDigit = code[5] == '0' ? '1' : '0';
        await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmEmailAsync(
                new ConfirmEmailInput { Email = user.Email!, Code = code[..5] + mutatedLastDigit }));

        var second = await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmEmailAsync(
                new ConfirmEmailInput { Email = user.Email!, Code = code }));
        second.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidEmailConfirmationCode);
    }

    [Fact]
    public async Task ConfirmPhone_Unknown_Number_And_Wrong_Code_Should_Return_Same_Error()
    {
        var user = await CreateUserAsync("cp-");
        const string phoneNumber = "13800138000";
        user.SetPhoneNumber(phoneNumber, false);
        (await _userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();

        var unknown = await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmPhoneNumberAsync(new ConfirmPhoneNumberInput
            {
                PhoneNumber = "13900139000",
                Code = "000000"
            }));
        unknown.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidPhoneConfirmationCode);

        var wrongCode = await Should.ThrowAsync<BusinessException>(
            () => _accountProAppService.ConfirmPhoneNumberAsync(new ConfirmPhoneNumberInput
            {
                PhoneNumber = phoneNumber,
                Code = "000000"
            }));
        wrongCode.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.InvalidPhoneConfirmationCode);

        var reloaded = await _userManager.FindByIdAsync(user.Id.ToString());
        reloaded.ShouldNotBeNull();
        reloaded!.PhoneNumberConfirmed.ShouldBeFalse("错误验证码不得翻转 PhoneNumberConfirmed");
    }

    [Fact]
    public async Task ConfirmPhone_Valid_Code_Should_Confirm()
    {
        var user = await CreateUserAsync("cp-ok-");
        const string phoneNumber = "13800138001";
        user.SetPhoneNumber(phoneNumber, false);
        (await _userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();

        var code = await _userManager.GenerateChangePhoneNumberTokenAsync(user, phoneNumber);
        await _accountProAppService.ConfirmPhoneNumberAsync(new ConfirmPhoneNumberInput
        {
            PhoneNumber = phoneNumber,
            Code = code
        });

        var reloaded = await _userManager.FindByIdAsync(user.Id.ToString());
        reloaded.ShouldNotBeNull();
        reloaded!.PhoneNumberConfirmed.ShouldBeTrue();
    }
}
