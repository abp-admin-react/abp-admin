using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using AbpAdmin.HttpStubs;
using AbpAdmin.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace AbpAdmin.Captcha;

public abstract class TurnstileValidatorTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly RecordingTurnstileHandler _handler;
    private readonly TurnstileCaptchaValidator _validator;
    private readonly ISettingManager _settingManager;

    protected TurnstileValidatorTests()
    {
        _handler = GetRequiredService<RecordingTurnstileHandler>();
        _validator = GetRequiredService<TurnstileCaptchaValidator>();
        _settingManager = GetRequiredService<ISettingManager>();
        _handler.Reset();
    }

    private async Task EnableCaptchaAsync()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaEnabled, "true");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaSecretKey, "test-secret");
    }

    [Fact]
    public async Task Valid_response_passes_and_posts_expected_form()
    {
        await EnableCaptchaAsync();
        _handler.Enqueue(HttpStatusCode.OK, """{"success":true}""");

        await _validator.ValidateAsync("tok");

        var request = _handler.RecordedRequests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri.ToString()
            .ShouldBe("https://challenges.cloudflare.com/turnstile/v0/siteverify");
        request.Form["secret"].ShouldBe("test-secret");
        request.Form["response"].ShouldBe("tok");
    }

    [Fact]
    public async Task Failed_verification_throws_captcha_failed()
    {
        await EnableCaptchaAsync();
        _handler.Enqueue(HttpStatusCode.OK,
            """{"success":false,"error-codes":["invalid-input-secret"]}""");

        var exception = await Should.ThrowAsync<BusinessException>(() => _validator.ValidateAsync("tok"));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.CaptchaFailed);
    }

    [Fact]
    public async Task Server_error_fails_closed_without_raw_exception()
    {
        await EnableCaptchaAsync();
        _handler.Enqueue(HttpStatusCode.InternalServerError, "upstream error", "text/plain");

        var exception = await Should.ThrowAsync<BusinessException>(() => _validator.ValidateAsync("tok"));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.CaptchaFailed);
    }

    [Fact]
    public async Task Enabled_without_secret_throws_not_configured_and_skips_http()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaEnabled, "true");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaSecretKey, null);

        var exception = await Should.ThrowAsync<BusinessException>(() => _validator.ValidateAsync("tok"));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.CaptchaNotConfigured);
        _handler.RecordedRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Enabled_with_blank_token_throws_captcha_failed_and_skips_http()
    {
        await EnableCaptchaAsync();

        var exception = await Should.ThrowAsync<BusinessException>(() => _validator.ValidateAsync(" "));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Account.CaptchaFailed);
        _handler.RecordedRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Disabled_switch_skips_http_call_entirely()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaEnabled, "false");

        await _validator.ValidateAsync(null);

        _handler.RecordedRequests.ShouldBeEmpty();
    }
}
