using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.RealTime;

[ExposeServices(typeof(IRealTimeNotifier))]
public class NullRealTimeNotifier : IRealTimeNotifier, ITransientDependency
{
    public virtual Task NotifyUserAsync(Guid userId, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public virtual Task NotifyUsersAsync(IEnumerable<Guid> userIds, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public virtual Task NotifyTenantAsync(Guid? tenantId, RealTimeMessage message, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
