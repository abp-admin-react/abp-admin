using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Monitoring;

public abstract class MonitoringAppServiceTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IServerMonitorAppService _serverMonitorAppService;
    private readonly ICacheMonitorAppService _cacheMonitorAppService;

    protected MonitoringAppServiceTests()
    {
        _serverMonitorAppService = GetRequiredService<IServerMonitorAppService>();
        _cacheMonitorAppService = GetRequiredService<ICacheMonitorAppService>();
    }

    [Fact]
    public async Task ServerMonitor_Should_Return_Metrics()
    {
        var dto = await _serverMonitorAppService.GetAsync();

        dto.MachineName.ShouldNotBeNullOrWhiteSpace();
        dto.ProcessorCount.ShouldBeGreaterThan(0);
        dto.UptimeSeconds.ShouldBeGreaterThanOrEqualTo(0);
        dto.WorkingSetBytes.ShouldBeGreaterThan(0);
        dto.GcHeapSizeBytes.ShouldBeGreaterThanOrEqualTo(0);
        dto.Gen0Collections.ShouldBeGreaterThanOrEqualTo(0);
        dto.ThreadCount.ShouldBeGreaterThan(0);
        dto.Disks.ShouldNotBeEmpty();
        dto.Disks.ShouldAllBe(d => d.TotalBytes >= d.FreeBytes);
    }

    [Fact]
    public async Task CacheMonitor_MemoryBackend_Should_Report_And_Reject_Enumeration()
    {
        var info = await _cacheMonitorAppService.GetInfoAsync();

        info.Backend.ShouldBe("memory");
        info.KeyPrefix.ShouldNotBeNull();
        info.ConnectionError.ShouldBeNull();
        info.InfoError.ShouldBeNull();

        (await Should.ThrowAsync<BusinessException>(() =>
                _cacheMonitorAppService.GetKeysAsync(null, 0, 100)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorRedisDisabled);
    }

    [Theory]
    [InlineData(null, null, "[ct]:**")]
    [InlineData("user", null, "[ct]:*user*")]
    [InlineData("c:", null, "c:**")]
    [InlineData("c:Volo", null, "c:*Volo*")]
    [InlineData("t:3a23", null, "t:*3a23*")]
    [InlineData("t:", null, "t:**")]
    [InlineData("AbpAdmin:", null, "[ct]:*AbpAdmin:*")]
    [InlineData("c", null, "[ct]:*c*")]
    [InlineData("C:", null, "[ct]:*C:*")]
    [InlineData("user*name", null, "[ct]:*user*name*")]
    [InlineData(null, "AbpAdmin:", "[ct]:*AbpAdmin:**")]
    [InlineData("user", "AbpAdmin:", "[ct]:*AbpAdmin:*user*")]
    [InlineData("c:Volo", "AbpAdmin:", "c:*AbpAdmin:*Volo*")]
    [InlineData("c:", "App1:", "c:*App1:**")]
    [InlineData("AbpAdmin:custom", "AbpAdmin:", "[ct]:*AbpAdmin:custom*")]
    public void ScanPattern_Should_Be_Anchored_To_The_Abp_Keyspace(
        string? prefix, string? keyPrefix, string expected)
    {
        CacheMonitorAppService.BuildScanPattern(prefix, keyPrefix).ShouldBe(expected);
    }

    [Fact]
    public void Info_Text_Parsing_Extracts_Whitelist_Fields_Only()
    {
        var infoText = "# Server\r\nredis_version:8.6.7\r\n\r\n# Memory\r\n" +
                       "used_memory:3354368\r\nused_memory_human:3.20M\r\n" +
                       "maxmemory:0\r\nmaxmemory_human:0B\r\n" +
                       "# Keyspace\r\ndb3:keys=781,expires=2,avg_ttl=0\r\n";
        var dto = new CacheMonitorInfoDto();

        CacheMonitorAppService.ApplyInfoText(dto, infoText);

        dto.RedisVersion.ShouldBe("8.6.7");
        dto.UsedMemoryBytes.ShouldBe(3354368);
        dto.MaxMemoryBytes.ShouldBe(0);
    }

    [Fact]
    public void Info_Text_Parsing_Tolerates_Null_And_Garbage()
    {
        var dto = new CacheMonitorInfoDto();
        CacheMonitorAppService.ApplyInfoText(dto, null);
        CacheMonitorAppService.ApplyInfoText(dto, "");
        CacheMonitorAppService.ApplyInfoText(dto, "no-colon-line\n:\n:bad\nused_memory:not-a-number\nredis_version:");

        dto.RedisVersion.ShouldBe("");
        dto.UsedMemoryBytes.ShouldBeNull();
        dto.MaxMemoryBytes.ShouldBeNull();
    }

    [Theory]
    [InlineData("other-system:key")]
    [InlineData("AbpAdmin:DataProtection-Keys:Development")]
    [InlineData("C:foo")]
    [InlineData("")]
    public async Task Value_Read_Rejects_Keys_Outside_The_Abp_Keyspace(string key)
    {
        (await Should.ThrowAsync<BusinessException>(() =>
                _cacheMonitorAppService.GetValueAsync(key)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorKeyNotAllowed);
    }

    [Theory]
    [InlineData("c:Volo.Abp.SettingManagement.Setting")]
    [InlineData("t:3a23d8e4, c:Volo.Abp.SettingManagement.Setting")]
    public async Task Value_Read_Passes_Keyspace_Guard_Then_Falls_To_Redis_Disabled(string key)
    {
        (await Should.ThrowAsync<BusinessException>(() =>
                _cacheMonitorAppService.GetValueAsync(key)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorRedisDisabled);
    }

    [Theory]
    [InlineData("other-system:key")]
    [InlineData("AbpAdmin:DataProtection-Keys:Development")]
    [InlineData("C:foo")]
    [InlineData("")]
    public async Task Key_Delete_Rejects_Keys_Outside_The_Abp_Keyspace(string key)
    {
        (await Should.ThrowAsync<BusinessException>(() =>
                _cacheMonitorAppService.DeleteKeyAsync(key)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorKeyNotAllowed);
    }

    [Theory]
    [InlineData("c:Volo.Abp.SettingManagement.Setting")]
    [InlineData("t:3a23d8e4, c:Volo.Abp.SettingManagement.Setting")]
    public async Task Key_Delete_Passes_Keyspace_Guard_Then_Falls_To_Redis_Disabled(string key)
    {
        (await Should.ThrowAsync<BusinessException>(() =>
                _cacheMonitorAppService.DeleteKeyAsync(key)))
            .Code.ShouldBe(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorRedisDisabled);
    }
}
