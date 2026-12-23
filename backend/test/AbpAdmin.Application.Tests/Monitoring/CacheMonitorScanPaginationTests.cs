using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shouldly;
using StackExchange.Redis;
using Volo.Abp.Caching;
using Xunit;

namespace AbpAdmin.Monitoring;

public class CacheMonitorScanPaginationTests
{
    public class ScriptedScanAppService : CacheMonitorAppService
    {
        private readonly Queue<(long Cursor, string[] Keys)> _replies;
        private readonly (long Cursor, string[] Keys) _fallback;

        public List<long> ReceivedCursors { get; } = new();
        public List<string> ReceivedPatterns { get; } = new();

        public ScriptedScanAppService()
            : this(Array.Empty<(long, string[])>())
        {
        }

        public ScriptedScanAppService(
            (long Cursor, string[] Keys)[] replies,
            (long Cursor, string[] Keys)? fallback = null,
            string? cacheKeyPrefix = null)
            : base(
                new CacheMonitorRedisConnection(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Redis:IsEnabled"] = "true",
                        ["Redis:Configuration"] = "not-dialed.invalid:1",
                    }).Build()),
                Options.Create(new AbpDistributedCacheOptions { KeyPrefix = cacheKeyPrefix ?? string.Empty }))
        {
            _replies = new Queue<(long, string[])>(replies);
            _fallback = fallback ?? (0, Array.Empty<string>());
        }

        public bool CheckAllowed(string key) => IsAllowedKey(key);

        protected override Task<IDatabase> GetDatabaseAsync() => Task.FromResult<IDatabase>(null!);

        protected override Task<(long Cursor, List<string> Keys)> ScanPageAsync(
            IDatabaseAsync database, long cursor, string pattern, int countHint)
        {
            ReceivedCursors.Add(cursor);
            ReceivedPatterns.Add(pattern);
            var reply = _replies.Count > 0 ? _replies.Dequeue() : _fallback;
            return Task.FromResult((reply.Cursor, reply.Keys.ToList()));
        }

        protected override Task<List<CacheKeyDto>> HydrateKeysAsync(IDatabase database, List<string> page)
            => Task.FromResult(page
                .Select(k => new CacheKeyDto { Key = k, Type = "string" })
                .ToList());
    }

    [Fact]
    public async Task First_Page_Always_Scans_At_Least_Once_Even_When_Server_Returns_Empty()
    {
        var service = new ScriptedScanAppService([(0, Array.Empty<string>())]);

        var result = await service.GetKeysAsync(null, 0, 50);

        service.ReceivedCursors.ShouldBe(new[] { 0L });
        result.Keys.ShouldBeEmpty();
        result.NextCursor.ShouldBe(0L);
    }

    [Fact]
    public async Task Overflow_Keys_Are_Buffered_And_Resumed_Via_Synthetic_Negative_Cursor()
    {
        var service = new ScriptedScanAppService(
        [
            (17, new[] { "c:1", "c:2", "c:3" }),
            (0, new[] { "c:4" }),
        ]);

        var first = await service.GetKeysAsync(null, 0, 2);

        first.Keys.Select(k => k.Key).ShouldBe(new[] { "c:1", "c:2" });
        first.NextCursor.ShouldBeLessThan(0);

        var second = await service.GetKeysAsync(null, first.NextCursor, 2);

        second.Keys.Select(k => k.Key).ShouldBe(new[] { "c:3", "c:4" });
        second.NextCursor.ShouldBe(0L);
        service.ReceivedCursors.ShouldBe(new[] { 0L, 17L });
    }

    [Fact]
    public async Task Unknown_Synthetic_Cursor_Returns_Empty_Page_Without_Scanning()
    {
        var service = new ScriptedScanAppService([(0, Array.Empty<string>())]);

        var result = await service.GetKeysAsync(null, -4242, 50);

        result.Keys.ShouldBeEmpty();
        result.NextCursor.ShouldBe(0L);
        service.ReceivedCursors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_Real_Cursor_Restarts_Scan_From_That_Cursor()
    {
        var service = new ScriptedScanAppService([(0, new[] { "c:x" })]);

        var result = await service.GetKeysAsync(null, 42, 50);

        result.Keys.Select(k => k.Key).ShouldBe(new[] { "c:x" });
        result.NextCursor.ShouldBe(0L);
        service.ReceivedCursors.ShouldBe(new[] { 42L });
    }

    [Fact]
    public async Task Sparse_Match_Fuse_Stops_At_Bounded_Iterations_And_Returns_Real_Cursor()
    {
        var service = new ScriptedScanAppService(
            Array.Empty<(long, string[])>(),
            fallback: (99, Array.Empty<string>()));

        var result = await service.GetKeysAsync(null, 0, 200);

        service.ReceivedCursors.Count.ShouldBe(201);
        service.ReceivedCursors.ShouldAllBe(c => c == 0 || c == 99);
        result.Keys.ShouldBeEmpty();
        result.NextCursor.ShouldBe(99L);
    }

    [Fact]
    public async Task Scan_Results_Are_PostFiltered_To_The_Abp_Keyspace()
    {
        var service = new ScriptedScanAppService(
        [
            (0, new[] { "c:ok-1", "other-system:key", "t:ok-2", "AbpAdmin:DataProtection-Keys:Production" }),
        ]);

        var result = await service.GetKeysAsync(null, 0, 50);

        result.Keys.Select(k => k.Key).ShouldBe(new[] { "c:ok-1", "t:ok-2" });
        result.NextCursor.ShouldBe(0L);
    }

    [Fact]
    public async Task Configured_Isolation_Prefix_Tightens_The_Boundary_To_Own_Keys_Only()
    {
        var tenantKey = "t:3a23d8e4-1122-3344-5566-778899aabbcc,c:MyCache,k:App1:k4";
        var service = new ScriptedScanAppService(
        [
            (0, new[] { "c:MyCache,k:App1:k1", "c:TheirCache,k:App2:k2", "c:NoPrefix:k3", tenantKey }),
        ],
        cacheKeyPrefix: "App1:");

        var result = await service.GetKeysAsync(null, 0, 50);

        result.Keys.Select(k => k.Key).ShouldBe(new[] { "c:MyCache,k:App1:k1", tenantKey });
    }

    [Fact]
    public void Configured_Isolation_Prefix_Guards_Read_And_Delete_Boundary()
    {
        var service = new ScriptedScanAppService(
            Array.Empty<(long, string[])>(),
            cacheKeyPrefix: "App1:");

        service.CheckAllowed("c:MyCache,k:App1:k1").ShouldBeTrue();
        service.CheckAllowed("t:3a23d8e4-1122-3344-5566-778899aabbcc,c:MyCache,k:App1:k1").ShouldBeTrue();
        service.CheckAllowed("c:TheirCache,k:App2:k2").ShouldBeFalse();
        service.CheckAllowed("c:NoPrefix:k3").ShouldBeFalse();
        service.CheckAllowed("other-system:key").ShouldBeFalse();
        service.CheckAllowed("App1:_AbpSomeHash").ShouldBeFalse();
    }

    [Fact]
    public async Task Synthetic_Cursor_From_A_Different_Pattern_Is_Treated_As_Dead()
    {
        var service = new ScriptedScanAppService([(17, new[] { "c:1", "c:2", "c:3" })]);

        var first = await service.GetKeysAsync(null, 0, 2);
        first.NextCursor.ShouldBeLessThan(0);

        var second = await service.GetKeysAsync("tenant", first.NextCursor, 2);

        second.Keys.ShouldBeEmpty();
        second.NextCursor.ShouldBe(0L);
        service.ReceivedCursors.ShouldBe(new[] { 0L });
    }
}
