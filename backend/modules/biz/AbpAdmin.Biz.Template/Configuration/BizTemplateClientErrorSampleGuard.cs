using System;
using Volo.Abp;

namespace AbpAdmin.Biz.Template.Configuration;

public static class BizTemplateClientErrorSampleGuard
{
    public const string TestingEnvironmentName = "Testing";

    public const string DevelopmentEnvironmentName = "Development";

    public static bool IsAllowedEnvironment(string? environmentName)
    {
        return string.Equals(environmentName, DevelopmentEnvironmentName, StringComparison.OrdinalIgnoreCase)
               || string.Equals(environmentName, TestingEnvironmentName, StringComparison.OrdinalIgnoreCase);
    }

    public static void EnsureCanEnable(bool enabled, IAbpHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        EnsureCanEnable(enabled, environment.EnvironmentName);
    }

    public static void EnsureCanEnable(bool enabled, string? environmentName)
    {
        if (!enabled)
        {
            return;
        }

        if (IsAllowedEnvironment(environmentName))
        {
            return;
        }

        throw new AbpInitializationException(
            "BizTemplate.EnableClientErrorSample 禁止在环境 " +
            $"'{environmentName ?? "(null)"}' 启用：该开关只用于错误协议接入样例，" +
            "仅 Development/Testing 允许打开，不能作为生产客户入口或多租户授权模板。");
    }
}
