using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Volo.Abp.Caching;

namespace AbpAdmin.OperationLogs;

public abstract class OperationLogParseFunctionBase : IOperationLogParseFunction
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromHours(1);

    private const int MaxCollectionItems = 20;

    private readonly IDistributedCache<OperationLogNameCacheItem> _cache;

    protected OperationLogParseFunctionBase(IDistributedCache<OperationLogNameCacheItem> cache)
    {
        _cache = cache;
    }

    public abstract string Name { get; }

    public virtual async ValueTask<string?> ResolveAsync(object? value)
    {
        if (value == null)
        {
            return null;
        }

        try
        {
            if (value is string or not IEnumerable)
            {
                return await ResolveSingleAsync(value);
            }

            var names = new List<string>();
            var enumerator = ((IEnumerable)value).GetEnumerator();
            try
            {
                while (enumerator.MoveNext())
                {
                    var name = await ResolveSingleAsync(enumerator.Current);
                    if (!string.IsNullOrEmpty(name))
                    {
                        names.Add(name);
                    }

                    if (names.Count >= MaxCollectionItems && enumerator.MoveNext())
                    {
                        names.Add("…");
                        break;
                    }
                }
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }

            return string.Join(", ", names);
        }
        catch
        {
            return null;
        }
    }

    private async ValueTask<string?> ResolveSingleAsync(object single)
    {
        if (!TryGetGuid(single, out var id))
        {
            return OperationLogDiffer.FormatValue(single);
        }

        var cacheKey = $"abpadmin:operation-log-name:{Name}:{id}";
        var cached = await _cache.GetAsync(cacheKey);
        if (cached?.Name != null)
        {
            return cached.Name;
        }

        var name = await FindNameAsync(id);
        if (string.IsNullOrEmpty(name))
        {
            name = $"未知({id.ToString()[..8]})";
        }

        await _cache.SetAsync(
            cacheKey,
            new OperationLogNameCacheItem { Name = name },
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl });

        return name;
    }

    private static bool TryGetGuid(object value, out Guid id)
    {
        if (value is Guid guid)
        {
            id = guid;
            return true;
        }

        return Guid.TryParse(value.ToString(), out id);
    }

    protected abstract ValueTask<string?> FindNameAsync(Guid id);
}
