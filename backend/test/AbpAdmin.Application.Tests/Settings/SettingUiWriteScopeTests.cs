using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.Abp.SettingUi;
using Shouldly;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Xunit;

namespace AbpAdmin.Settings;

public abstract class SettingUiWriteScopeTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly ISettingUiAppService _settingUiAppService;
    private readonly ISettingProvider _settingProvider;

    protected SettingUiWriteScopeTests()
    {
        _settingUiAppService = GetRequiredService<ISettingUiAppService>();
        _settingProvider = GetRequiredService<ISettingProvider>();
    }

    [Fact]
    public async Task Non_Ui_Domain_Setting_Is_Skipped_By_The_Write_Face()
    {
        await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
        {
            [FormKey(SettingUiWriteScopeTestSettingProvider.DomainOnlyName)] = "attacker-value",
        });

        (await _settingProvider.GetOrNullAsync(SettingUiWriteScopeTestSettingProvider.DomainOnlyName))
            .ShouldBe("domain-default");
    }

    [Fact]
    public async Task Non_Ui_Domain_Setting_Is_Skipped_Even_When_Submitted_As_Bare_Name()
    {
        await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
        {
            [SettingUiWriteScopeTestSettingProvider.DomainOnlyName] = "attacker-value",
        });

        (await _settingProvider.GetOrNullAsync(SettingUiWriteScopeTestSettingProvider.DomainOnlyName))
            .ShouldBe("domain-default");
    }

    [Fact]
    public async Task Ui_Registered_Setting_Is_Still_Writable()
    {
        await _settingUiAppService.SetSettingValuesAsync(new Dictionary<string, string>
        {
            [FormKey(SettingUiWriteScopeTestSettingProvider.UiRegisteredName)] = "ui-new-value",
        });

        (await _settingProvider.GetOrNullAsync(SettingUiWriteScopeTestSettingProvider.UiRegisteredName))
            .ShouldBe("ui-new-value");
    }

    [Fact]
    public async Task Tenant_Cannot_Save_Or_Reset_An_Inherited_Global_Field()
    {
        var name = SettingUiWriteScopeTestSettingProvider.GlobalUiName;
        await _settingUiAppService.SetSettingValuesAsync(new() { [name] = "forest" });

        using (GetRequiredService<ICurrentTenant>().Change(Guid.NewGuid()))
        {
            var groups = await _settingUiAppService.GroupSettingDefinitionsAsync();
            var field = groups.SelectMany(group => group.SettingInfos).Single(info => info.Name == name);
            field.Properties["CanWriteInCurrentScope"].ShouldBe(false);
            await _settingUiAppService.SetSettingValuesAsync(new() { [name] = "river" });
            await _settingUiAppService.ResetSettingValuesAsync([name]);
        }

        (await _settingProvider.GetOrNullAsync(name)).ShouldBe("forest");
    }

    private static string FormKey(string settingName) =>
        SettingUiConst.FormNamePrefix + string.Join("_", settingName.Split('.'));
}
