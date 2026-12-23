using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.RealTime;

public abstract class RealTimeNotifierTests<TStartupModule> : AbpAdminDomainTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IRealTimeNotifier _notifier;

    protected RealTimeNotifierTests()
    {
        _notifier = GetRequiredService<IRealTimeNotifier>();
    }

    [Fact]
    public void Should_Resolve_NullRealTimeNotifier_Without_SignalR_Host()
    {
        _notifier.ShouldBeOfType<NullRealTimeNotifier>();
    }

    [Fact]
    public async Task Null_Notifier_Should_Complete_Silently()
    {
        var message = new RealTimeMessage
        {
            Name = RealTimeMessageNames.Notification,
            Payload = new { Title = "test" }
        };

        await _notifier.NotifyUserAsync(Guid.NewGuid(), message);
        await _notifier.NotifyUsersAsync([Guid.NewGuid(), Guid.NewGuid()], message);
        await _notifier.NotifyTenantAsync(Guid.NewGuid(), message);
        await _notifier.NotifyTenantAsync(null, message);
    }
}
