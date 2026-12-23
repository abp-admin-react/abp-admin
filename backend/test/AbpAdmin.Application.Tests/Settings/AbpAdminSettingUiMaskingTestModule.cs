using AbpAdmin.OperationLogs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Modularity;

namespace AbpAdmin.Settings;

[DependsOn(typeof(AbpAdminApplicationTestModule))]
public class AbpAdminSettingUiMaskingTestModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.Replace(
            ServiceDescriptor.Singleton<IOperationLogWriter, RecordingOperationLogWriter>());

        context.Services.AddHttpContextAccessor();
    }
}
