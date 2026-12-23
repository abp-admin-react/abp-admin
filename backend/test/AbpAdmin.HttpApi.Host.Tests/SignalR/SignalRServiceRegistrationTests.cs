using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.RealTime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.AspNetCore.SignalR;
using Xunit;

namespace AbpAdmin.SignalR;

public class SignalRServiceRegistrationTests
{
    private const string DefaultHubLifetimeManagerName = "DefaultHubLifetimeManager`1";
    private const string RedisHubLifetimeManagerName = "RedisHubLifetimeManager`1";

    private static readonly KeyValuePair<string, string?>[] BackplaneEnabledConfiguration =
    [
        new("SignalR:UseRedisBackplane", "true"),
        new("Redis:Configuration", "127.0.0.1:6399")
    ];

    [Fact]
    public async Task Backplane_Off_As_Shipped_Registers_Only_DefaultHubLifetimeManager()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();

        var descriptors = HubLifetimeManagerDescriptors(services);

        descriptors.Count.ShouldBe(1);
        descriptors[0].ImplementationType?.Name.ShouldBe(DefaultHubLifetimeManagerName);
    }

    [Fact]
    public async Task Backplane_On_Appends_RedisHubLifetimeManager_After_Default_So_It_Wins()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(BackplaneEnabledConfiguration);

        var descriptors = HubLifetimeManagerDescriptors(services);

        descriptors.Count.ShouldBe(2);
        descriptors[0].ImplementationType?.Name.ShouldBe(DefaultHubLifetimeManagerName);
        descriptors[^1].ImplementationType?.Name.ShouldBe(RedisHubLifetimeManagerName);
    }

    [Fact]
    public async Task Backplane_On_Derives_ChannelPrefix_From_Environment_Name()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(BackplaneEnabledConfiguration);

        await using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<RedisOptions>>().Value;

        options.Configuration.ChannelPrefix.ToString().ShouldBe("AbpAdmin:SignalR:Development");
    }

    [Fact]
    public async Task Backplane_On_Keeps_Default_Self_Built_Redis_Connection()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(BackplaneEnabledConfiguration);

        await using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<RedisOptions>>().Value;

        options.ConnectionFactory.ShouldBeNull();
    }

    [Fact]
    public async Task Host_Replaces_NullRealTimeNotifier_With_SignalRRealTimeNotifier()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();

        var descriptors = services
            .Where(d => d.ServiceType == typeof(IRealTimeNotifier))
            .ToList();

        descriptors.Count.ShouldBe(1);
        descriptors[0].ImplementationType.ShouldBe(typeof(SignalRRealTimeNotifier));
    }

    [Fact]
    public async Task NotificationHub_Is_Registered_For_Auto_Hub_Map_With_Explicit_Route()
    {
        var builder = await HostUnderTest.CreateBuilderAsync(useAutofac: true);

        await using var app = builder.Build();

        var hubs = app.Services.GetRequiredService<IOptions<AbpSignalROptions>>().Value.Hubs;

        var hub = hubs.SingleOrDefault(h => h.HubType == typeof(NotificationHub));
        hub.ShouldNotBeNull(
            "NotificationHub 没有进入 AbpSignalROptions.Hubs，端点阶段不会被映射。" +
            "检查 AbpAspNetCoreSignalRModule 是否仍在 [DependsOn] 链上、Hub 是否带 [DisableAutoHubMap]。");
        hub.RoutePattern.ShouldBe("/signalr-hubs/notification");
    }

    private static List<ServiceDescriptor> HubLifetimeManagerDescriptors(IServiceCollection services)
    {
        return services
            .Where(d => d.ServiceType == typeof(HubLifetimeManager<>))
            .ToList();
    }
}
