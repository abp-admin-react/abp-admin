using Volo.Abp.Application.Dtos;
using AbpAdmin.Grids;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Volo.Abp;
using Volo.Abp.Caching;

namespace AbpAdmin.Monitoring;

/// <summary>浏览和维护本应用的 Redis 缓存。内存缓存不支持枚举键。</summary>
[Authorize(AbpAdminPermissions.CacheMonitor.Default)]
public class CacheMonitorAppService : AbpAdminAppService, ICacheMonitorAppService
{
    protected const int ContentPreviewLimit = 8 * 1024;

    protected const int CollectionPreviewLimit = 100;

    private readonly CacheMonitorRedisConnection _redisConnection;
    private readonly AbpDistributedCacheOptions _cacheOptions;

    public CacheMonitorAppService(
        CacheMonitorRedisConnection redisConnection,
        IOptions<AbpDistributedCacheOptions> cacheOptions)
    {
        _redisConnection = redisConnection;
        _cacheOptions = cacheOptions.Value;
    }

    public virtual async Task<PagedResultDto<CacheKeyDto>> QueryAsync(string? prefix, GridQueryInput input)
    {
        var grid = new GridQueryDefinition<CacheKeyDto>()
            .SearchableField("key", x => x.Key)
            .SearchableField("type", x => x.Type)
            .Field("sizeBytes", x => x.SizeBytes)
            .Field("ttlSeconds", x => x.TtlSeconds);
        grid.Filter(Array.Empty<CacheKeyDto>().AsQueryable(), input);
        var database = await RequireDatabaseAsync();
        var pattern = BuildScanPattern(prefix, _cacheOptions.KeyPrefix);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var cancellation = LazyServiceProvider.LazyGetRequiredService<Volo.Abp.Threading.ICancellationTokenProvider>().Token;
        long cursor = 0;
        do
        {
            cancellation.ThrowIfCancellationRequested();
            var chunk = await ScanPageAsync(database, cursor, pattern, 200);
            cursor = chunk.Cursor;
            names.UnionWith(chunk.Keys.Where(IsAllowedKey));
        } while (cursor != 0);

        if (string.IsNullOrWhiteSpace(input.Keyword) && input.Filters.All(f => f.Field == "key")
            && input.Sort.All(s => s.Field == "key"))
        {
            var page = grid.ReadSnapshot(names.Select(k => new CacheKeyDto { Key = k }), input, "key", x => x.Key);
            var details = await HydrateKeysAsync(database, page.Items.Select(row => row.Key).ToList());
            return new PagedResultDto<CacheKeyDto>(page.TotalCount, details);
        }

        var snapshot = new List<CacheKeyDto>(names.Count);
        foreach (var batch in names.Chunk(200))
        {
            cancellation.ThrowIfCancellationRequested();
            snapshot.AddRange(await HydrateKeysAsync(database, batch.ToList()));
        }
        return grid.ReadSnapshot(snapshot, input, "key", x => x.Key);
    }

    public virtual async Task<CacheMonitorInfoDto> GetInfoAsync()
    {
        var dto = new CacheMonitorInfoDto
        {
            Backend = "memory",
            KeyPrefix = _cacheOptions.KeyPrefix
        };

        if (!_redisConnection.IsEnabled)
        {
            return dto;
        }

        dto.Backend = "redis";

        IDatabase database;
        try
        {
            database = await GetDatabaseAsync();
        }
        catch (Exception ex)
        {
            dto.ConnectionError = ex.Message;
            return dto;
        }

        var infoErrors = new List<string>();
        var sizeTask = database.ExecuteAsync("DBSIZE");
        var infoTask = database.ExecuteAsync("INFO");
        try
        {
            dto.TotalKeys = (long)await sizeTask;
        }
        catch (Exception ex)
        {
            infoErrors.Add($"DBSIZE：{ex.Message}");
        }

        try
        {
            var rawInfo = await infoTask;
            ApplyInfoText(dto, rawInfo.IsNull ? null : rawInfo.ToString());
        }
        catch (Exception ex)
        {
            infoErrors.Add($"INFO：{ex.Message}");
        }

        if (infoErrors.Count > 0)
        {
            dto.InfoError = string.Join("；", infoErrors);
        }

        return dto;
    }

    internal static void ApplyInfoText(CacheMonitorInfoDto dto, string? infoText)
    {
        if (infoText == null)
        {
            return;
        }

        foreach (var line in infoText.Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }
            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            switch (key)
            {
                case "redis_version":
                    dto.RedisVersion = value;
                    break;
                case "used_memory":
                    dto.UsedMemoryBytes = long.TryParse(value, out var used) ? used : null;
                    break;
                case "maxmemory":
                    dto.MaxMemoryBytes = long.TryParse(value, out var max) ? max : null;
                    break;
            }
        }
    }

    public virtual async Task<CacheKeyListResultDto> GetKeysAsync(string? prefix, long cursor, int maxResultCount)
    {
        var database = await RequireDatabaseAsync();
        maxResultCount = Math.Clamp(maxResultCount, 1, 200);

        var pattern = BuildScanPattern(prefix, _cacheOptions.KeyPrefix);

        List<string> keys;
        long scanCursor;

        if (cursor == 0)
        {
            keys = new List<string>();
            scanCursor = 0;
        }
        else if (PageBuffer.TryRemove(cursor, out var buffered) && buffered.Pattern == pattern)
        {
            keys = buffered.OverflowKeys;
            scanCursor = buffered.ScanCursor;
        }
        else if (cursor < 0)
        {
            return new CacheKeyListResultDto { Keys = new List<CacheKeyDto>(), NextCursor = 0 };
        }
        else
        {
            keys = new List<string>();
            scanCursor = cursor;
        }

        if (cursor == 0)
        {
            var first = await ScanPageAsync(database, 0, pattern, maxResultCount);
            scanCursor = first.Cursor;
            keys.AddRange(first.Keys.Where(IsAllowedKey));
        }

        var maxScanIterations = 200;
        while (keys.Count < maxResultCount && scanCursor != 0 && maxScanIterations-- > 0)
        {
            var result = await ScanPageAsync(database, scanCursor, pattern, maxResultCount);
            scanCursor = result.Cursor;
            keys.AddRange(result.Keys.Where(IsAllowedKey));
        }

        var page = keys.Take(maxResultCount).ToList();
        var overflow = keys.Skip(maxResultCount).ToList();

        long nextCursor;
        if (overflow.Count > 0)
        {
            nextCursor = Interlocked.Decrement(ref _pageCursorSeed);
            PageBuffer[nextCursor] = (pattern, overflow, scanCursor);

            if (PageBuffer.Count > PageBufferCapacity)
            {
                PageBuffer.Clear();
            }
        }
        else
        {
            nextCursor = scanCursor;
        }

        var dtos = await HydrateKeysAsync(database, page);

        return new CacheKeyListResultDto
        {
            Keys = dtos,
            NextCursor = nextCursor
        };
    }

    protected virtual async Task<List<CacheKeyDto>> HydrateKeysAsync(IDatabase database, List<string> page)
    {
        var batch = database.CreateBatch();
        var typeTasks = page.Select(k => batch.KeyTypeAsync(k)).ToList();
        var ttlTasks = page.Select(k => batch.KeyTimeToLiveAsync(k)).ToList();
        var sizeTasks = page.Select(k => GetMemoryUsageAsync(batch, k)).ToList();
        batch.Execute();
        await Task.WhenAll(typeTasks.Select(t => (Task)t)
            .Concat(ttlTasks.Select(t => (Task)t))
            .Concat(sizeTasks.Select(t => (Task)t)));

        var dtos = new List<CacheKeyDto>(page.Count);
        for (var i = 0; i < page.Count; i++)
        {
            var type = await typeTasks[i];
            var ttl = await ttlTasks[i];
            dtos.Add(new CacheKeyDto
            {
                Key = page[i],
                Type = type.ToString().ToLowerInvariant(),
                SizeBytes = await sizeTasks[i],
                TtlSeconds = ttl == null ? null : (long)Math.Ceiling(ttl.Value.TotalSeconds)
            });
        }

        return dtos;
    }

    private static readonly ConcurrentDictionary<long, (string Pattern, List<string> OverflowKeys, long ScanCursor)> PageBuffer = new();

    private static long _pageCursorSeed;

    private const int PageBufferCapacity = 128;

    public virtual async Task<CacheValueDto> GetValueAsync(string key)
    {
        AssertAbpKey(key);
        var database = await RequireDatabaseAsync();

        var type = await database.KeyTypeAsync(key);
        var ttl = await database.KeyTimeToLiveAsync(key);
        var builder = new StringBuilder();
        var truncated = new TruncationFlag();
        string? dataField = null;

        switch (type)
        {
            case RedisType.String:
                var value = await database.StringGetAsync(key);
                AppendPreview(builder, value.ToString(), ref truncated.Value);
                break;

            case RedisType.Hash:
                await AppendHashPreviewAsync(database, key, builder, truncated);
                dataField = await ReadDataFieldAsync(database, key);
                break;

            case RedisType.List:
                await AppendListPreviewAsync(database, key, builder, truncated);
                break;

            case RedisType.Set:
                await AppendSetPreviewAsync(database, key, builder, truncated);
                break;

            case RedisType.SortedSet:
                await AppendSortedSetPreviewAsync(database, key, builder, truncated);
                break;

            default:
                builder.Append($"（{type} 类型不支持内容预览）");
                break;
        }

        return new CacheValueDto
        {
            Key = key,
            Type = type.ToString().ToLowerInvariant(),
            TtlSeconds = ttl == null ? null : (long)Math.Ceiling(ttl.Value.TotalSeconds),
            Content = builder.ToString(),
            Truncated = truncated.Value,
            DataField = dataField
        };
    }

    private sealed class TruncationFlag
    {
        public bool Value;
    }

    [Authorize(AbpAdminPermissions.CacheMonitor.Manage)]
    public virtual async Task DeleteKeyAsync(string key)
    {
        AssertAbpKey(key);
        var database = await RequireDatabaseAsync();
        await database.KeyDeleteAsync(key);
    }

    [Authorize(AbpAdminPermissions.CacheMonitor.Manage)]
    public virtual async Task SetValueAsync(CacheSetValueInput input)
    {
        AssertAbpKey(input.Key);
        if (input.Value.Length > WritableValueLimit)
        {
            throw new UserFriendlyException($"值长度 {input.Value.Length} 超过上限 {WritableValueLimit} 字符——排障工具不承运大对象。");
        }

        var database = await RequireDatabaseAsync();
        var type = await database.KeyTypeAsync(input.Key);
        var now = DateTimeOffset.UtcNow;

        if (type == RedisType.Hash)
        {
            var (currentAbs, currentSld) = await ReadMetadataAsync(database, input.Key);
            await WriteHashEntryAsync(database, input.Key, input.Value, currentAbs, currentSld,
                input.AbsoluteExpirationSeconds, input.SlidingExpirationSeconds, now);
            return;
        }

        if (type == RedisType.String)
        {
            var (abs, sld) = MergeMetadata(null, null,
                input.AbsoluteExpirationSeconds, input.SlidingExpirationSeconds, now);
            var ttl = ComputeRedisTtl(abs, sld, now);
            AssertFutureTtl(ttl);
            await database.StringSetAsync(input.Key, input.Value, ttl);
            return;
        }

        throw new UserFriendlyException($"仅支持 hash / string 键的写值（当前类型：{type}）。");
    }

    [Authorize(AbpAdminPermissions.CacheMonitor.Manage)]
    public virtual async Task RefreshAsync(CacheRefreshInput input)
    {
        AssertAbpKey(input.Key);
        var database = await RequireDatabaseAsync();
        var type = await database.KeyTypeAsync(input.Key);
        var now = DateTimeOffset.UtcNow;

        if (type == RedisType.Hash)
        {
            var (currentAbs, currentSld) = await ReadMetadataAsync(database, input.Key);
            await WriteHashEntryAsync(database, input.Key, value: null, currentAbs, currentSld,
                input.AbsoluteExpirationSeconds, input.SlidingExpirationSeconds, now);
            return;
        }

        if (type == RedisType.String)
        {
            if (!input.AbsoluteExpirationSeconds.HasValue && !input.SlidingExpirationSeconds.HasValue)
            {
                throw new UserFriendlyException("string 键没有过期元数据，改期必须显式提供绝对或滑动过期（秒）。");
            }

            var (abs, sld) = MergeMetadata(null, null,
                input.AbsoluteExpirationSeconds, input.SlidingExpirationSeconds, now);
            var ttl = ComputeRedisTtl(abs, sld, now);
            AssertFutureTtl(ttl);
            await database.KeyExpireAsync(input.Key, ttl!.Value);
            return;
        }

        throw new UserFriendlyException($"仅支持 hash / string 键的改期（当前类型：{type}）。");
    }

    internal const string AbsoluteExpirationField = "absexp";
    internal const string SlidingExpirationField = "sldexp";
    internal const string DataField = "data";

    internal const int WritableValueLimit = ContentPreviewLimit;

    protected virtual async Task<string?> ReadDataFieldAsync(IDatabaseAsync database, string key)
    {
        var value = await database.HashGetAsync(key, DataField);
        var text = value.IsNull ? null : (string?)value;
        return text is { Length: <= WritableValueLimit } ? text : null;
    }

    protected virtual async Task WriteHashEntryAsync(
        IDatabase database, string key, string? value,
        long? currentAbsoluteMs, TimeSpan? currentSliding,
        long? absoluteSeconds, long? slidingSeconds, DateTimeOffset now)
    {
        var (abs, sld) = MergeMetadata(currentAbsoluteMs, currentSliding, absoluteSeconds, slidingSeconds, now);
        var ttl = ComputeRedisTtl(abs, sld, now);
        AssertFutureTtl(ttl);

        var entries = new List<HashEntry>(3)
        {
            new(AbsoluteExpirationField, (abs ?? -1).ToString(CultureInfo.InvariantCulture)),
            new(SlidingExpirationField, (sld?.Ticks ?? -1).ToString(CultureInfo.InvariantCulture)),
        };
        if (value != null)
        {
            entries.Add(new HashEntry(DataField, value));
        }
        await database.HashSetAsync(key, [.. entries]);
        if (ttl.HasValue)
        {
            await database.KeyExpireAsync(key, ttl.Value);
        }
    }

    protected virtual async Task<(long? AbsoluteExpirationUnixMs, TimeSpan? SlidingExpiration)> ReadMetadataAsync(
        IDatabaseAsync database, string key)
    {
        var values = await database.HashGetAsync(key, [AbsoluteExpirationField, SlidingExpirationField]);
        return ParseMetadata(values[0], values[1]);
    }

    internal static (long? AbsoluteExpirationUnixMs, TimeSpan? SlidingExpiration) ParseMetadata(
        RedisValue absoluteMs, RedisValue slidingTicks)
    {
        long? abs = null;
        if (!absoluteMs.IsNull && long.TryParse(absoluteMs.ToString(), CultureInfo.InvariantCulture, out var a) && a > 0)
        {
            abs = a;
        }

        TimeSpan? sld = null;
        if (!slidingTicks.IsNull && long.TryParse(slidingTicks.ToString(), CultureInfo.InvariantCulture, out var s) && s > 0)
        {
            sld = TimeSpan.FromTicks(s);
        }

        return (abs, sld);
    }

    internal static (long? AbsoluteExpirationUnixMs, TimeSpan? SlidingExpiration) MergeMetadata(
        long? currentAbsoluteMs, TimeSpan? currentSliding,
        long? absoluteSeconds, long? slidingSeconds, DateTimeOffset now)
    {
        var abs = absoluteSeconds.HasValue
            ? now.AddSeconds(absoluteSeconds.Value).ToUnixTimeMilliseconds()
            : currentAbsoluteMs;
        var sld = slidingSeconds.HasValue ? TimeSpan.FromSeconds(slidingSeconds.Value) : currentSliding;
        return (abs, sld);
    }

    internal static TimeSpan? ComputeRedisTtl(long? absoluteMs, TimeSpan? sliding, DateTimeOffset now)
    {
        TimeSpan? absTtl = absoluteMs.HasValue
            ? TimeSpan.FromMilliseconds(absoluteMs.Value - now.ToUnixTimeMilliseconds())
            : null;
        if (absTtl.HasValue && sliding.HasValue)
        {
            return absTtl.Value < sliding.Value ? absTtl : sliding;
        }

        return absTtl ?? sliding;
    }

    internal static void AssertFutureTtl(TimeSpan? ttl)
    {
        if (ttl is { } value && value <= TimeSpan.Zero)
        {
            throw new UserFriendlyException(
                $"过期时间已过（按新口径 TTL={value.TotalSeconds:F0} 秒），写值/改期拒绝执行；要立即删除请用删除功能。");
        }
    }

    protected virtual async Task<IDatabase> GetDatabaseAsync()
    {
        var multiplexer = await _redisConnection.GetMultiplexerAsync()
            ?? throw new InvalidOperationException(
                _redisConnection.LastConnectError is { Length: > 0 } error
                    ? $"Redis 连接失败：{error}"
                    : "Redis 缓存未启用。");
        return multiplexer.GetDatabase();
    }

    protected virtual async Task<IDatabase> RequireDatabaseAsync()
    {
        if (!_redisConnection.IsEnabled)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorRedisDisabled)
                .WithData("Reason", "当前缓存后端是 Memory，无法枚举键。请在启用 Redis 后使用本功能。");
        }

        return await GetDatabaseAsync();
    }

    protected virtual void AssertAbpKey(string key)
    {
        if (!IsAllowedKey(key))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Monitoring.CacheMonitorKeyNotAllowed)
                .WithData("KeyPrefix", string.IsNullOrEmpty(_cacheOptions.KeyPrefix)
                    ? "c: / t:"
                    : $"c: / t: 且 k: 段含隔离前缀 {_cacheOptions.KeyPrefix}");
        }
    }

    protected virtual bool IsAllowedKey(string key)
    {
        if (!key.StartsWith("c:", StringComparison.Ordinal) &&
            !key.StartsWith("t:", StringComparison.Ordinal))
        {
            return false;
        }

        var keyPrefix = _cacheOptions.KeyPrefix;
        return string.IsNullOrEmpty(keyPrefix) ||
               key.Contains(",k:" + keyPrefix, StringComparison.Ordinal);
    }

    internal static string BuildScanPattern(string? prefix, string? keyPrefix)
    {
        prefix ??= string.Empty;
        string anchor;
        if (prefix.StartsWith("c:", StringComparison.Ordinal))
        {
            anchor = "c:";
            prefix = prefix[2..];
        }
        else if (prefix.StartsWith("t:", StringComparison.Ordinal))
        {
            anchor = "t:";
            prefix = prefix[2..];
        }
        else
        {
            anchor = "[ct]:";
        }

        var containsIsolation = !string.IsNullOrEmpty(keyPrefix) &&
                                prefix.Contains(keyPrefix, StringComparison.Ordinal);
        if (string.IsNullOrEmpty(keyPrefix) || containsIsolation)
        {
            return $"{anchor}*{prefix}*";
        }
        return $"{anchor}*{keyPrefix}*{prefix}*";
    }

    protected static async Task<long?> GetMemoryUsageAsync(IDatabaseAsync database, string key)
    {
        try
        {
            var usage = await database.ExecuteAsync("MEMORY", "USAGE", key);
            return usage.IsNull ? null : (long)usage;
        }
        catch (RedisException)
        {
            return null;
        }
    }

    protected virtual async Task<(long Cursor, List<string> Keys)> ScanPageAsync(
        IDatabaseAsync database, long cursor, string pattern, int countHint)
    {
        var result = await database.ExecuteAsync(
            "SCAN",
            cursor.ToString(),
            "MATCH", pattern,
            "COUNT", countHint.ToString());
        return (
            long.Parse((string)result[0]!),
            ((RedisResult[])result[1]!).Select(r => (string)r!).ToList());
    }

    private static async Task AppendHashPreviewAsync(
        IDatabaseAsync database, string key, StringBuilder builder, TruncationFlag truncated)
    {
        var result = await database.ExecuteAsync(
            "HSCAN", key, "0", "COUNT", CollectionPreviewLimit.ToString());
        var flat = (RedisResult[])result[1]!;
        var pairs = new List<(string Name, string Value)>();
        for (var i = 0; i + 1 < flat.Length && pairs.Count < CollectionPreviewLimit; i += 2)
        {
            pairs.Add(((string)flat[i]!, (string)flat[i + 1]!));
        }

        foreach (var entry in pairs)
        {
            if (!TryAppendLine(builder, $"{entry.Name} = {entry.Value}", ref truncated.Value))
            {
                break;
            }
        }
    }

    private static async Task AppendListPreviewAsync(
        IDatabaseAsync database, string key, StringBuilder builder, TruncationFlag truncated)
    {
        var items = await database.ListRangeAsync(key, 0, CollectionPreviewLimit - 1);
        foreach (var item in items)
        {
            if (!TryAppendLine(builder, item.ToString(), ref truncated.Value))
            {
                break;
            }
        }

        var total = await database.ListLengthAsync(key);
        if (total > CollectionPreviewLimit && !truncated.Value)
        {
            builder.AppendLine($"…（共 {total} 项，仅展示前 {CollectionPreviewLimit}）");
        }
    }

    private static async Task AppendSetPreviewAsync(
        IDatabaseAsync database, string key, StringBuilder builder, TruncationFlag truncated)
    {
        var result = await database.ExecuteAsync(
            "SSCAN", key, "0", "COUNT", CollectionPreviewLimit.ToString());
        var members = ((RedisResult[])result[1]!)
            .Take(CollectionPreviewLimit)
            .Select(r => (string)r!)
            .OrderBy(member => member, StringComparer.Ordinal);
        foreach (var member in members)
        {
            if (!TryAppendLine(builder, member, ref truncated.Value))
            {
                break;
            }
        }
    }

    private static async Task AppendSortedSetPreviewAsync(
        IDatabaseAsync database, string key, StringBuilder builder, TruncationFlag truncated)
    {
        var sorted = await database.SortedSetRangeByRankWithScoresAsync(
            key, start: 0, stop: CollectionPreviewLimit - 1);
        foreach (var entry in sorted)
        {
            if (!TryAppendLine(builder, $"{entry.Element} (score: {entry.Score})", ref truncated.Value))
            {
                break;
            }
        }
    }

    private static void AppendPreview(StringBuilder builder, string content, ref bool truncated)
    {
        if (content.Length <= ContentPreviewLimit)
        {
            builder.Append(content);
            return;
        }

        builder.Append(content[..ContentPreviewLimit]);
        truncated = true;
    }

    private static bool TryAppendLine(StringBuilder builder, string line, ref bool truncated)
    {
        if (builder.Length + line.Length > ContentPreviewLimit)
        {
            truncated = true;
            return false;
        }

        builder.AppendLine(line);
        return true;
    }
}
