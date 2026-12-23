using System;
using System.Threading.Tasks;
using AbpAdmin.Account;
using AbpAdmin.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Modularity;
using Volo.Abp.SettingManagement;
using Xunit;

namespace AbpAdmin.Captcha;

public abstract class ImageCaptchaTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly CaptchaImageAppService _captchaImageAppService;
    private readonly ImageCaptchaManager _imageCaptchaManager;
    private readonly LoginCaptchaManager _loginCaptchaManager;
    private readonly ISettingManager _settingManager;

    protected ImageCaptchaTests()
    {
        _captchaImageAppService = GetRequiredService<CaptchaImageAppService>();
        _imageCaptchaManager = GetRequiredService<ImageCaptchaManager>();
        _loginCaptchaManager = GetRequiredService<LoginCaptchaManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    private async Task ResetCaptchaSettingsAsync()
    {
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaEnabled, "false");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaProvider, "Turnstile");
        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaSiteKey, null);
    }

    [Fact]
    public async Task Generate_Should_Return_Png_DataUrl()
    {
        var dto = await _captchaImageAppService.GetAsync();

        dto.Id.ShouldNotBe(Guid.Empty);
        dto.ImageDataUrl.ShouldStartWith("data:image/png;base64,");
        var bytes = Convert.FromBase64String(dto.ImageDataUrl["data:image/png;base64,".Length..]);
        bytes.Length.ShouldBeGreaterThan(100);
        bytes[0].ShouldBe((byte)0x89);
        bytes[1].ShouldBe((byte)'P');
        bytes[2].ShouldBe((byte)'N');
        bytes[3].ShouldBe((byte)'G');
    }

    [Fact]
    public async Task Validate_Should_Consume_Once_And_Ignore_Case()
    {
        var id = Guid.NewGuid();
        await _imageCaptchaManager.RememberAsync(id, "AB3D");

        (await _imageCaptchaManager.ValidateAndConsumeAsync(id, " ab3d ")).ShouldBeTrue();

        (await _imageCaptchaManager.ValidateAndConsumeAsync(id, "AB3D")).ShouldBeFalse();
    }

    [Fact]
    public async Task Validate_Wrong_Code_Or_Unknown_Id_Should_Fail()
    {
        var id = Guid.NewGuid();
        await _imageCaptchaManager.RememberAsync(id, "AB3D");

        (await _imageCaptchaManager.ValidateAndConsumeAsync(id, "WRONG")).ShouldBeFalse();
        (await _imageCaptchaManager.ValidateAndConsumeAsync(id, "AB3D")).ShouldBeFalse();

        (await _imageCaptchaManager.ValidateAndConsumeAsync(Guid.NewGuid(), "AB3D")).ShouldBeFalse();
    }

    [Fact]
    public async Task Provider_Matrix_Should_Follow_Settings()
    {
        await ResetCaptchaSettingsAsync();

        (await _loginCaptchaManager.GetProviderAsync()).ShouldBeNull();
        await _loginCaptchaManager.ValidateAsync(null, null, null);

        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaEnabled, "true");
        (await _loginCaptchaManager.GetProviderAsync()).ShouldBeNull();

        await _settingManager.SetGlobalAsync(AbpAdminSettings.Account.CaptchaProvider, "Image");
        (await _loginCaptchaManager.GetProviderAsync()).ShouldBe(LoginCaptchaManager.ProviderImage);
        (await Should.ThrowAsync<BusinessException>(() =>
                _loginCaptchaManager.ValidateAsync(null, null, null)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Account.CaptchaFailed);

        var id = Guid.NewGuid();
        await _imageCaptchaManager.RememberAsync(id, "AB3D");
        await _loginCaptchaManager.ValidateAsync(null, id, "ab3d");

        await ResetCaptchaSettingsAsync();
    }
}
