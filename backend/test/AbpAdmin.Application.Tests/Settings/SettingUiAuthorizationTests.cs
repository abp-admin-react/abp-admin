using System.Linq;
using AbpAdmin.Permissions;
using EasyAbp.Abp.SettingUi.Authorization;
using Microsoft.AspNetCore.Authorization;
using Shouldly;
using Xunit;

namespace AbpAdmin.Settings;

public class SettingUiAuthorizationTests
{
    [Fact]
    public void AbpAdminSettingUiAppService_Should_Require_ShowSettingPage_At_Class_Level()
    {
        var attributes = typeof(AbpAdminSettingUiAppService)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        attributes.ShouldNotBeEmpty();
        attributes.ShouldContain(a => a.Policy == SettingUiPermissions.ShowSettingPage);
    }

    [Theory]
    [InlineData(nameof(AbpAdminSettingUiAppService.SetSettingValuesAsync))]
    [InlineData(nameof(AbpAdminSettingUiAppService.ResetSettingValuesAsync))]
    public void Write_Entries_Should_Require_SettingUi_Update_At_Method_Level(string methodName)
    {
        var method = typeof(AbpAdminSettingUiAppService)
            .GetMethods()
            .SingleOrDefault(m => m.Name == methodName
                         && m.DeclaringType == typeof(AbpAdminSettingUiAppService));

        method.ShouldNotBeNull(
            $"AbpAdminSettingUiAppService 不再覆写 {methodName}——覆写是写权限门禁(method-level Authorize)" +
            $"和操作日志(OnCompleted)的挂载点,删除即丢失两者。");

        var attributes = method
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)
            .Cast<AuthorizeAttribute>()
            .ToList();

        attributes.ShouldNotBeEmpty($"写入口 {methodName} 缺方法级授权");
        attributes.ShouldContain(a => a.Policy == AbpAdminPermissions.SettingUi.Update);
    }
}
