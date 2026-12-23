using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using EasyAbp.Abp.SettingUi;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Xunit;

namespace AbpAdmin.Notifications;

public abstract class SettingUiMaskingTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ISettingUiAppService _settingUiAppService;
    private readonly ISettingManager _settingManager;
    private readonly ISettingProvider _settingProvider;

    protected SettingUiMaskingTests()
    {
        _settingUiAppService = GetRequiredService<ISettingUiAppService>();
        _settingManager = GetRequiredService<ISettingManager>();
        _settingProvider = GetRequiredService<ISettingProvider>();
    }

    [Fact]
    public void SettingUiAppService_Should_Be_Replaced_By_Masked_Implementation()
    {
        var target = _settingUiAppService is Castle.DynamicProxy.IProxyTargetAccessor accessor
            ? accessor.DynProxyGetTarget()
            : _settingUiAppService;
        target.ShouldBeAssignableTo<AbpAdminSettingUiAppService>();
    }

    [Fact]
    public async Task Encrypted_Settings_Should_Not_Be_Returned_In_Plaintext()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.AliyunAccessKeySecret, "top-secret-value");
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.AliyunAccessKeyId, "plain-akid");
            await _settingManager.SetGlobalAsync("Abp.Mailing.Smtp.Password", "smtp-password-123");
        });

        try
        {
            var groups = await WithUnitOfWorkAsync(async () =>
                await _settingUiAppService.GroupSettingDefinitionsAsync());

            var allInfos = groups.SelectMany(g => g.SettingInfos).ToList();

            var secret = allInfos.First(x => x.Name == AbpAdminSettings.Sms.AliyunAccessKeySecret);
            secret.Value.ShouldBeNull();
            secret.Properties["Type"].ShouldBe("password");
            var smtpPassword = allInfos.First(x => x.Name == "Abp.Mailing.Smtp.Password");
            smtpPassword.Value.ShouldBeNull();
            smtpPassword.Properties["Type"].ShouldBe("password");

            var akid = allInfos.First(x => x.Name == AbpAdminSettings.Sms.AliyunAccessKeyId);
            akid.Value.ShouldBe("plain-akid");
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
            {
                await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.AliyunAccessKeySecret, null);
                await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.AliyunAccessKeyId, null);
                await _settingManager.SetGlobalAsync("Abp.Mailing.Smtp.Password", null);
            });
        }
    }

    [Fact]
    public async Task Empty_Value_Should_Not_Clear_Encrypted_Setting()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.TencentCloudSecretKey, "existing-secret"));

        try
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
                {
                    ["Setting_AbpAdmin_Sms_TencentCloud_SecretKey"] = ""
                }));

            var value = await WithUnitOfWorkAsync(async () =>
                await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSecretKey));
            value.ShouldBe("existing-secret");

            await WithUnitOfWorkAsync(async () =>
                await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
                {
                    ["Setting_AbpAdmin_Sms_TencentCloud_SecretKey"] = "new-secret"
                }));

            value = await WithUnitOfWorkAsync(async () =>
                await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSecretKey));
            value.ShouldBe("new-secret");
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.TencentCloudSecretKey, null));
        }
    }

    [Fact]
    public async Task Explicit_Reset_Should_Clear_Encrypted_Setting()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.TencentCloudSecretKey, "to-be-reset"));

        try
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingUiAppService.ResetSettingValuesAsync(
                    [AbpAdminSettings.Sms.TencentCloudSecretKey]));

            var value = await WithUnitOfWorkAsync(async () =>
                await _settingProvider.GetOrNullAsync(AbpAdminSettings.Sms.TencentCloudSecretKey));
            value.ShouldBeNull();
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetGlobalAsync(AbpAdminSettings.Sms.TencentCloudSecretKey, null));
        }
    }

    [Fact]
    public async Task Set_And_Reset_Should_Write_Operation_Log_With_Names_Only()
    {
        var recorder = GetRequiredService<AbpAdmin.OperationLogs.IOperationLogWriter>()
            .ShouldBeAssignableTo<RecordingOperationLogWriter>()!;
        recorder.Entries.Clear();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
            {
                ["Setting_AbpAdmin_Account_PreventEmailEnumeration"] = "true",
                ["Setting_AbpAdmin_Sms_Aliyun_AccessKeySecret"] = ""
            });
        });

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingUiAppService.ResetSettingValuesAsync(
                [AbpAdminSettings.Sms.TencentCloudSecretKey]);
        });

        recorder.Entries.Count.ShouldBe(2);

        var setEntry = recorder.Entries[0];
        setEntry.SubType.ShouldBe("保存设置值");
        setEntry.Success.ShouldBeTrue();
        setEntry.Extra!.ShouldContain("AbpAdmin.Account.PreventEmailEnumeration");
        setEntry.Extra!.ShouldNotContain("Setting_");
        setEntry.Extra!.ShouldNotContain("AbpAdmin.Sms.Aliyun.AccessKeySecret");

        var resetEntry = recorder.Entries[1];
        resetEntry.SubType.ShouldBe("重置设置值");
        resetEntry.Success.ShouldBeTrue();
        resetEntry.Extra!.ShouldContain(AbpAdminSettings.Sms.TencentCloudSecretKey);

        foreach (var entry in recorder.Entries)
        {
            entry.Extra!.ShouldNotContain("new-secret");
            entry.Action!.ShouldNotContain("new-secret");
        }
    }

    [Fact]
    public async Task Host_Reset_Should_Clear_Tenant_Null_Key_Row()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetAsync(
                AbpAdminSettings.System.SiteTitle, "stale",
                TenantSettingValueProvider.ProviderName, null));

        try
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingUiAppService.ResetSettingValuesAsync(
                    [AbpAdminSettings.System.SiteTitle]));

            var value = await WithUnitOfWorkAsync(async () =>
                await _settingProvider.GetOrNullAsync(AbpAdminSettings.System.SiteTitle));
            value.ShouldBe("AbpAdmin");
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetAsync(
                    AbpAdminSettings.System.SiteTitle, null,
                    TenantSettingValueProvider.ProviderName, null));
        }
    }

    [Fact]
    public async Task Tenant_Reset_Should_Not_Wipe_Global_Layer()
    {
        await WithUnitOfWorkAsync(async () =>
            await _settingManager.SetGlobalAsync(AbpAdminSettings.System.SiteTitle, "global-value"));

        try
        {
            var currentTenant = GetRequiredService<ICurrentTenant>();
            using (currentTenant.Change(Guid.NewGuid()))
            {
                await WithUnitOfWorkAsync(async () =>
                    await _settingUiAppService.ResetSettingValuesAsync(
                        [AbpAdminSettings.System.SiteTitle]));
            }

            var value = await WithUnitOfWorkAsync(async () =>
                await _settingProvider.GetOrNullAsync(AbpAdminSettings.System.SiteTitle));
            value.ShouldBe("global-value");
        }
        finally
        {
            await WithUnitOfWorkAsync(async () =>
                await _settingManager.SetGlobalAsync(AbpAdminSettings.System.SiteTitle, null));
        }
    }
}
