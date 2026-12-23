using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Medallion.Threading;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.Redis;

public class RedisStartupPostureTests
{
    [Theory]
    [InlineData("false", "127.0.0.1:1", false)]
    [InlineData("true", "", false)]
    [InlineData("true", "127.0.0.1:1,connectRetry=0,connectTimeout=300", true)]
    public async Task Readiness_checks_only_the_configured_shared_redis_connection(
        string enabled, string connection, bool expected)
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("Redis:IsEnabled", enabled),
            new KeyValuePair<string, string?>("Redis:Configuration", connection),
        ]);
        await using var provider = services.BuildServiceProvider();
        var registrations = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        var redis = registrations.SingleOrDefault(check => check.Name == "Redis");
        if (!expected)
        {
            redis.ShouldBeNull();
            return;
        }

        redis.ShouldNotBeNull();
        redis.Timeout.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        var result = await redis.Factory(provider).CheckHealthAsync(new HealthCheckContext { Registration = redis });
        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldNotBeNull().ShouldNotContain("127.0.0.1");
    }

    private static IConfiguration Config(params KeyValuePair<string, string?>[] pairs)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(pairs)
            .Build();
    }

    [Theory]
    [InlineData("true", "false", "redis:6379", true)]
    [InlineData("true", null, "redis:6379", false)]
    [InlineData("true", "true", "redis:6379", false)]
    [InlineData("false", "false", "redis:6379", false)]
    [InlineData(null, "false", "redis:6379", false)]
    [InlineData("true", "false", null, false)]
    [InlineData("true", "false", "  ", false)]
    public void Incoherent_Posture_Detection_Follows_The_Documented_Key_Semantics(
        string? backplane, string? redisEnabled, string? redisConfiguration, bool expected)
    {
        var pairs = new List<KeyValuePair<string, string?>>();
        if (backplane != null) pairs.Add(new("SignalR:UseRedisBackplane", backplane));
        if (redisEnabled != null) pairs.Add(new("Redis:IsEnabled", redisEnabled));
        if (redisConfiguration != null) pairs.Add(new("Redis:Configuration", redisConfiguration));

        AbpAdminHttpApiHostModule.ShouldWarnOnIncoherentRedisPosture(Config([.. pairs]))
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData("Production", "true", "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", true)]
    [InlineData("Production", "true", "127.0.0.1:6379", true)]
    [InlineData("Production", "true", "redis.internal:6379", false)]
    [InlineData("Development", "true", "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", false)]
    [InlineData("Production", "true", null, false)]
    [InlineData("Staging", "true", "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", true)]
    [InlineData("Production", null, "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", true)]
    [InlineData("Production", "", "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", true)]
    [InlineData("Production", "false", "127.0.0.1:6379,defaultDatabase=0,abortConnect=false", false)]
    public void Template_Default_Configuration_Warning(
        string environment, string? redisEnabled, string? redisConfiguration, bool expected)
    {
        var pairs = new List<KeyValuePair<string, string?>>();
        if (redisEnabled != null) pairs.Add(new("Redis:IsEnabled", redisEnabled));
        if (redisConfiguration != null) pairs.Add(new("Redis:Configuration", redisConfiguration));

        AbpAdminHttpApiHostModule.ShouldWarnOnTemplateRedisConfiguration(Config([.. pairs]), environment)
            .ShouldBe(expected);
    }

    [Fact]
    public void Shipped_Template_Constant_Stays_In_Sync_With_Cache_Json()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AbpAdmin.slnx")))
        {
            dir = dir.Parent;
        }

        dir.ShouldNotBeNull("未能定位 backend 根（AbpAdmin.slnx）");
        var cacheJson = File.ReadAllText(Path.Combine(
            dir.FullName, "framework-app", "AbpAdmin.HttpApi.Host", "Configuration", "Cache.json"));
        cacheJson.ShouldContain(AbpAdminHttpApiHostModule.ShippedTemplateRedisConfiguration,
            Case.Insensitive,
            "Cache.json 随库基线与宿主告警常量漂移——同步两处（及本文件 InlineData）后重跑");
    }

    [Fact]
    public async Task First_Use_Fails_Fast_Explicitly_And_Enters_Cooldown_Instead_Of_Caching_Forever()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("Redis:IsEnabled", "true"),
            new KeyValuePair<string, string?>("Redis:Configuration", "127.0.0.1:1"),
        ]);
        await using var provider = services.BuildServiceProvider();

        Should.Throw<Exception>(() =>
            provider.GetRequiredService<IDistributedLockProvider>());

        var second = Should.Throw<InvalidOperationException>(() =>
            provider.GetRequiredService<IDistributedLockProvider>());
        second.Message.ShouldContain("cooldown");
        second.InnerException.ShouldNotBeNull();
    }

    [Fact]
    public async Task Disposed_Connection_Refuses_Further_Use_Instead_Of_Resurrecting()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("Redis:IsEnabled", "true"),
            new KeyValuePair<string, string?>("Redis:Configuration", "127.0.0.1:1"),
        ]);
        var provider = services.BuildServiceProvider();

        var repository = provider.GetRequiredService<IOptions<KeyManagementOptions>>()
            .Value.XmlRepository;
        repository.ShouldNotBeNull();

        var connectionType = typeof(AbpAdmin.Modules.SharedRedisConnection);
        var connection = provider.GetRequiredService(connectionType);
        await provider.DisposeAsync();

        Should.Throw<ObjectDisposedException>(() => repository!.GetAllElements());
    }

    [Fact]
    public async Task Invalid_RedisIsEnabled_Fails_Host_Startup_Instead_Of_Silently_Disabling_Locks()
    {
        await Should.ThrowAsync<Exception>(() => HostUnderTest.CreateBuilderAsync(
        [
            new KeyValuePair<string, string?>("Redis:IsEnabled", "yes"),
            new KeyValuePair<string, string?>("Redis:Configuration", "127.0.0.1:1"),
        ]));
    }

    [Fact]
    public async Task Shared_Connection_Fails_Fast_Even_When_String_Opts_Out_Via_AbortConnectFalse()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(
        [
            new KeyValuePair<string, string?>("Redis:IsEnabled", "true"),
            new KeyValuePair<string, string?>("Redis:Configuration", "127.0.0.1:1,abortConnect=false"),
        ]);
        await using var provider = services.BuildServiceProvider();

        Should.Throw<Exception>(() =>
            provider.GetRequiredService<IDistributedLockProvider>());
    }

    [Fact]
    public void Production_Template_Keeps_The_Multi_Instance_Posture()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AbpAdmin.slnx")))
        {
            directory = directory.Parent;
        }
        directory.ShouldNotBeNull("测试程序集应位于仓库内，向上能找到 AbpAdmin.slnx");

        var productionJson = Path.Combine(
            directory.FullName, "framework-app", "AbpAdmin.HttpApi.Host", "appsettings.Production.json");
        File.Exists(productionJson).ShouldBeTrue();

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(productionJson, optional: false)
            .Build();

        configuration.GetValue<bool>("SignalR:UseRedisBackplane").ShouldBeTrue();
        configuration.GetValue<bool>("Redis:IsEnabled").ShouldBeTrue();
        configuration.GetValue<bool>("Quartz:UsePersistentStore").ShouldBeTrue();
    }
}
