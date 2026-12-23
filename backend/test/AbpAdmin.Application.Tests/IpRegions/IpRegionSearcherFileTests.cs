using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace AbpAdmin.IpRegions;

public class IpRegionSearcherFileTests
{
    [Fact]
    public void Ipv4_Public_Should_Resolve()
    {
        var searcher = TryCreate();
        if (searcher == null) return;

        searcher.Search("8.8.8.8").ShouldNotBeNull();
    }

    [Fact]
    public void Ipv6_Public_Should_Resolve()
    {
        var searcher = TryCreate();
        if (searcher == null) return;

        var location = searcher.Search("240e:56:4000::a4");
        location.ShouldNotBeNull();
        location.ShouldContain("中国");
    }

    [Fact]
    public void Ipv4_Mapped_Ipv6_Should_Route_To_V4_Stack()
    {
        var searcher = TryCreate();
        if (searcher == null) return;

        var direct = searcher.Search("8.8.8.8");
        var mapped = searcher.Search("::ffff:8.8.8.8");
        mapped.ShouldNotBeNull();
        mapped.ShouldBe(direct);
    }

    [Fact]
    public void Invalid_Ip_Should_Return_Null()
    {
        var searcher = TryCreate();
        if (searcher == null) return;

        searcher.Search("not-an-ip").ShouldBeNull();
        searcher.Search("").ShouldBeNull();
    }

    private static IIpRegionSearcher? TryCreate()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent!)
        {
            var candidate = Path.Combine(dir.FullName, "etc", "ip2region");
            var v4 = Path.Combine(candidate, "ip2region_v4.xdb");
            var v6 = Path.Combine(candidate, "ip2region_v6.xdb");
            if (!File.Exists(v4))
            {
                continue;
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["IpRegion:DbPath"] = v4,
                    ["IpRegion:DbPathV6"] = File.Exists(v6) ? v6 : null,
                })
                .Build();

            return new IpRegionSearcher(
                configuration,
                new TestHostEnvironment(),
                NullLogger<IpRegionSearcher>.Instance);
        }

        return null;
    }

    private sealed class TestHostEnvironment : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string ApplicationName { get; set; } = "AbpAdmin.Tests";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
