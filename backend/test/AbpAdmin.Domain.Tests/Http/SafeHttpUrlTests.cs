using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AbpAdmin.Http;

public class SafeHttpUrlTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.0.1")]
    [InlineData("10.0.0.1")]
    [InlineData("10.255.255.255")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.254")]
    [InlineData("0.0.0.3")]
    [InlineData("198.18.5.5")]
    [InlineData("224.0.0.1")]
    [InlineData("239.1.1.1")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    public void IsBlockedAddress_blocks_reserved_ipv4(string ip)
        => SafeHttpUrl.IsBlockedAddress(IPAddress.Parse(ip)).ShouldBeTrue();

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("192.167.1.1")]
    [InlineData("198.17.0.1")]
    [InlineData("223.255.255.255")]
    public void IsBlockedAddress_allows_public_ipv4(string ip)
        => SafeHttpUrl.IsBlockedAddress(IPAddress.Parse(ip)).ShouldBeFalse();

    [Theory]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456:789a::1")]
    [InlineData("ff02::1")]
    [InlineData("2001:db8::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    public void IsBlockedAddress_blocks_reserved_ipv6(string ip)
        => SafeHttpUrl.IsBlockedAddress(IPAddress.Parse(ip)).ShouldBeTrue();

    [Theory]
    [InlineData("fec0::1")]
    [InlineData("fb00::1")]
    [InlineData("64:ff9b:0:1::1")]
    [InlineData("2001:db7::1")]
    public void IsBlockedAddress_allows_public_ipv6_outside_edges(string ip)
        => SafeHttpUrl.IsBlockedAddress(IPAddress.Parse(ip)).ShouldBeFalse();

    [Theory]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2001:4860:4860::8888")]
    public void IsBlockedAddress_allows_public_ipv6(string ip)
        => SafeHttpUrl.IsBlockedAddress(IPAddress.Parse(ip)).ShouldBeFalse();

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data/", "169.254.169.254")]
    [InlineData("http://10.0.0.5:8080/hook", "10.0.0.5")]
    [InlineData("http://[::1]/hook", "::1")]
    [InlineData("http://user:pass@192.168.1.10/hook", "192.168.1.10")]
    [InlineData("http://2130706433/hook", "127.0.0.1")]
    public async Task GetBlockedHostAsync_blocks_ip_literal_urls(string url, string expectedHost)
        => (await SafeHttpUrl.GetBlockedHostAsync(url)).ShouldBe(expectedHost);

    [Theory]
    [InlineData("http://8.8.8.8/dns-query")]
    [InlineData("https://[2606:4700:4700::1111]/")]
    public async Task GetBlockedHostAsync_allows_public_ip_literals(string url)
        => (await SafeHttpUrl.GetBlockedHostAsync(url)).ShouldBeNull();

    [Fact]
    public async Task GetBlockedHostAsync_blocks_loopback_via_dns()
        => (await SafeHttpUrl.GetBlockedHostAsync("http://localhost/hook")).ShouldNotBeNull();

    [Fact]
    public async Task GetBlockedHostAsync_allows_unresolvable_host()
        => (await SafeHttpUrl.GetBlockedHostAsync("http://no-such-host.invalid/hook")).ShouldBeNull();

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("/relative/path")]
    [InlineData("ftp://8.8.8.8/file")]
    public async Task GetBlockedHostAsync_returns_null_for_non_http_urls(string url)
        => (await SafeHttpUrl.GetBlockedHostAsync(url)).ShouldBeNull();

    private static IConfiguration Config(params (string Key, string? Value)[] entries)
        => new ConfigurationBuilder().AddInMemoryCollection(
            entries.ToDictionary(e => e.Key, e => (string?)e.Value)).Build();

    [Fact]
    public async Task Gate_overload_allows_intranet_only_when_switch_is_true()
    {
        const string key = "Test:AllowIntranetTargets";
        const string url = "http://10.0.0.5/hook";

        (await SafeHttpUrl.GetBlockedHostAsync(url, Config(), key)).ShouldNotBeNull();
        (await SafeHttpUrl.GetBlockedHostAsync(url, Config((key, "yes")), key)).ShouldNotBeNull();
        (await SafeHttpUrl.GetBlockedHostAsync(url, Config((key, "false")), key)).ShouldNotBeNull();
        (await SafeHttpUrl.GetBlockedHostAsync(url, Config((key, "true")), key)).ShouldBeNull();
    }

    [Fact]
    public void NoRedirect_factory_disables_auto_redirect()
        => SafeHttpUrl.CreateNoRedirectPrimaryHandler().AllowAutoRedirect.ShouldBeFalse();
}
