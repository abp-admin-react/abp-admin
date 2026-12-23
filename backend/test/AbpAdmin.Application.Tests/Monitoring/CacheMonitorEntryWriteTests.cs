using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shouldly;
using StackExchange.Redis;
using Volo.Abp;
using Volo.Abp.Caching;
using Xunit;

namespace AbpAdmin.Monitoring;

public class CacheMonitorEntryWriteTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    public class GuardProbeAppService : CacheMonitorAppService
    {
        public GuardProbeAppService(string? keyPrefix = null, bool redisEnabled = false)
            : base(
                new CacheMonitorRedisConnection(new ConfigurationBuilder()
                    .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
                    {
                        ["Redis:IsEnabled"] = redisEnabled ? "true" : "false",
                        ["Redis:Configuration"] = "not-dialed.invalid:1",
                    }).Build()),
                Options.Create(new AbpDistributedCacheOptions { KeyPrefix = keyPrefix ?? string.Empty }))
        {
        }

        protected override Task<IDatabase> GetDatabaseAsync() => Task.FromResult<IDatabase>(null!);
    }

    [Fact]
    public void ParseMetadata_Minus1_And_Missing_Fields_Are_Unset()
    {
        var (abs, sld) = CacheMonitorAppService.ParseMetadata("-1", RedisValue.Null);
        abs.ShouldBeNull();
        sld.ShouldBeNull();
    }

    [Fact]
    public void ParseMetadata_Valid_Fields_Are_Decoded()
    {
        var (abs, sld) = CacheMonitorAppService.ParseMetadata("1770000000000", "12000000000");
        abs.ShouldBe(1770000000000L);
        sld.ShouldBe(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public void MergeMetadata_Null_Inputs_Keep_Current_Metadata()
    {
        var (abs, sld) = CacheMonitorAppService.MergeMetadata(
            1770000000000L, TimeSpan.FromMinutes(10), null, null, Now);
        abs.ShouldBe(1770000000000L);
        sld.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void MergeMetadata_Provided_Seconds_Override_And_Are_Relative_To_Now()
    {
        var (abs, sld) = CacheMonitorAppService.MergeMetadata(
            1770000000000L, TimeSpan.FromMinutes(10), 3600, 300, Now);
        abs.ShouldBe(Now.AddHours(1).ToUnixTimeMilliseconds());
        sld.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void ComputeRedisTtl_Both_Present_Takes_Minimum()
    {
        var ttl = CacheMonitorAppService.ComputeRedisTtl(
            Now.AddHours(1).ToUnixTimeMilliseconds(), TimeSpan.FromMinutes(5), Now);
        ttl.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void ComputeRedisTtl_Single_Side_Is_Used()
    {
        CacheMonitorAppService.ComputeRedisTtl(Now.AddMinutes(30).ToUnixTimeMilliseconds(), null, Now)
            .ShouldBe(TimeSpan.FromMinutes(30));
        CacheMonitorAppService.ComputeRedisTtl(null, TimeSpan.FromMinutes(30), Now)
            .ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public void ComputeRedisTtl_No_Metadata_Is_Persistent()
    {
        CacheMonitorAppService.ComputeRedisTtl(null, null, Now).ShouldBeNull();
    }

    [Fact]
    public void ComputeRedisTtl_Past_Absolute_Expiration_Is_Negative()
    {
        var ttl = CacheMonitorAppService.ComputeRedisTtl(
            Now.AddMinutes(-1).ToUnixTimeMilliseconds(), TimeSpan.FromMinutes(30), Now);
        ttl.ShouldNotBeNull();
        ttl.Value.ShouldBeLessThan(TimeSpan.Zero);
    }

    [Fact]
    public void AssertFutureTtl_Past_Ttl_Is_Rejected_Not_Silently_Deleted()
    {
        Should.Throw<UserFriendlyException>(() =>
            CacheMonitorAppService.AssertFutureTtl(TimeSpan.FromSeconds(-60)));
        Should.NotThrow(() => CacheMonitorAppService.AssertFutureTtl(TimeSpan.FromMinutes(5)));
        Should.NotThrow(() => CacheMonitorAppService.AssertFutureTtl(null));
    }

    [Fact]
    public async Task SetValue_Disallowed_Key_Is_Rejected_Before_Any_Database_Access()
    {
        var service = new GuardProbeAppService(keyPrefix: "AbpAdmin:");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            service.SetValueAsync(new CacheSetValueInput
            {
                Key = "c:Volo.Abp.SettingManagement.Setting,k:OtherApp:x",
                Value = "{}",
            }));
        ex.Code.ShouldBe("AbpAdmin:CacheMonitorKeyNotAllowed");
    }

    [Fact]
    public async Task Refresh_Disallowed_Key_Is_Rejected_Before_Any_Database_Access()
    {
        var service = new GuardProbeAppService(keyPrefix: "AbpAdmin:");

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            service.RefreshAsync(new CacheRefreshInput { Key = "t:tenant-id,c:OtherApp,k:x" }));
        ex.Code.ShouldBe("AbpAdmin:CacheMonitorKeyNotAllowed");
    }

    [Fact]
    public async Task SetValue_Allowed_Key_Reaches_Backend_Gate()
    {
        var service = new GuardProbeAppService(keyPrefix: "AbpAdmin:", redisEnabled: false);

        var ex = await Should.ThrowAsync<BusinessException>(() =>
            service.SetValueAsync(new CacheSetValueInput
            {
                Key = "c:Volo.Abp.SettingManagement.Setting,k:AbpAdmin:x",
                Value = "{}",
            }));
        ex.Code.ShouldBe("AbpAdmin:CacheMonitorRedisDisabled");
    }
}
