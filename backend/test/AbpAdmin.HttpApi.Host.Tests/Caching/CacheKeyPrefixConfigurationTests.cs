using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Caching;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.Caching;

public class CacheKeyPrefixConfigurationTests
{
    [Fact]
    public async Task Configured_Prefix_Is_Applied_To_All_Distributed_Cache_Keys()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("DistributedCache:KeyPrefix", "TestApp:"),
        ]);
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<AbpDistributedCacheOptions>>()
            .Value.KeyPrefix.ShouldBe("TestApp:");
    }

    [Fact]
    public async Task Absent_Prefix_Keeps_The_Default_Empty_Structural_Prefix()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("DistributedCache:KeyPrefix", ""),
        ]);
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<AbpDistributedCacheOptions>>()
            .Value.KeyPrefix.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Instance_Discriminator_Is_The_Default_When_KeyPrefix_Not_Configured()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("DistributedCache:KeyPrefix", ""),
            new KeyValuePair<string, string?>("App:InstanceDiscriminator", "shop-a"),
        ]);
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<AbpDistributedCacheOptions>>()
            .Value.KeyPrefix.ShouldBe("shop-a");
    }


    [Fact]
    public async Task Shipped_Configuration_Uses_Abpadmin_Prefix()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<AbpDistributedCacheOptions>>()
            .Value.KeyPrefix.ShouldBe("abpadmin:");
    }

    [Fact]
    public async Task Explicit_KeyPrefix_Wins_Over_The_Instance_Discriminator()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("DistributedCache:KeyPrefix", "Explicit:"),
            new KeyValuePair<string, string?>("App:InstanceDiscriminator", "shop-a"),
        ]);
        await using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IOptions<AbpDistributedCacheOptions>>()
            .Value.KeyPrefix.ShouldBe("Explicit:");
    }
}
