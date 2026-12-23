using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.IpRegions;

public abstract class IpLocationResolverTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IIpLocationResolver _resolver;

    protected IpLocationResolverTests()
    {
        _resolver = GetRequiredService<IIpLocationResolver>();
    }

    [Fact]
    public async Task Public_Ip_Should_Be_Formatted()
    {
        (await _resolver.ResolveAsync("112.17.10.23"))
            .ShouldBe("中国 浙江省 杭州市 电信");
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:10.1.2.3")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.1.1")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    public async Task Private_And_Loopback_Should_Short_Circuit(string ip)
    {
        (await _resolver.ResolveAsync(ip)).ShouldBe("内网IP");
    }

    [Fact]
    public async Task Miss_And_Empty_Should_Return_Null()
    {
        (await _resolver.ResolveAsync(StubIpRegionSearcher.MissIp)).ShouldBeNull();
        (await _resolver.ResolveAsync(null)).ShouldBeNull();
        (await _resolver.ResolveAsync("")).ShouldBeNull();
        (await _resolver.ResolveAsync("not-an-ip")).ShouldBeNull();
    }

    [Fact]
    public async Task ResolveMany_Should_Deduplicate_And_Map()
    {
        var map = await _resolver.ResolveManyAsync(
        [
            "112.17.10.23",
            "112.17.10.23",
            "127.0.0.1",
            null,
            StubIpRegionSearcher.MissIp,
        ]);

        map.Count.ShouldBe(3);
        map["112.17.10.23"].ShouldBe("中国 浙江省 杭州市 电信");
        map["127.0.0.1"].ShouldBe("内网IP");
        map[StubIpRegionSearcher.MissIp].ShouldBeNull();
    }
}
