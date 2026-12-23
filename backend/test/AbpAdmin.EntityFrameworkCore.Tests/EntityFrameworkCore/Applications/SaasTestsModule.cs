using System.Collections.Concurrent;
using System.Threading.Tasks;
using AbpAdmin.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.Modularity;

namespace AbpAdmin.EntityFrameworkCore.Applications;

public class RecordingFakeTenantDatabaseCreator : ITenantDatabaseCreator, AbpAdmin.Saas.ITenantDatabaseCreationRecorder
{
    public ConcurrentQueue<string> ReceivedConnectionStrings { get; } = new();

    public Task CreateIfNotExistsAsync(string connectionString)
    {
        ReceivedConnectionStrings.Enqueue(connectionString);
        return Task.CompletedTask;
    }
}

[DependsOn(typeof(AbpAdminEntityFrameworkCoreTestModule))]
public class SaasTestsModule : AbpModule
{
    public override void PostConfigureServices(ServiceConfigurationContext context)
    {
        var fake = new RecordingFakeTenantDatabaseCreator();
        context.Services.RemoveAll<ITenantDatabaseCreator>();
        context.Services.AddSingleton<AbpAdmin.Saas.ITenantDatabaseCreationRecorder>(fake);
        context.Services.AddSingleton<ITenantDatabaseCreator>(fake);
    }
}
