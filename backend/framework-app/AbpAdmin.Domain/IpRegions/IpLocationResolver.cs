using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.IpRegions;

public interface IIpLocationResolver
{
    ValueTask<string?> ResolveAsync(string? ipAddress);

    Task<Dictionary<string, string?>> ResolveManyAsync(IEnumerable<string?> ipAddresses);
}

public class IpLocationResolver : IIpLocationResolver, ITransientDependency
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromDays(7);

    private readonly IIpRegionSearcher _searcher;
    private readonly IDistributedCache<IpLocationCacheItem> _cache;

    public IpLocationResolver(
        IIpRegionSearcher searcher,
        IDistributedCache<IpLocationCacheItem> cache)
    {
        _searcher = searcher;
        _cache = cache;
    }

    public virtual async ValueTask<string?> ResolveAsync(string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(ipAddress) || !IPAddress.TryParse(ipAddress, out _))
        {
            return null;
        }

        if (IsPrivateAddress(ipAddress))
        {
            return "内网IP";
        }

        var cached = await TryGetCacheAsync(ipAddress);
        if (cached != null)
        {
            return cached.Location;
        }

        var location = FormatRegion(_searcher.Search(ipAddress));
        await TrySetCacheAsync(ipAddress, new IpLocationCacheItem { Location = location });

        return location;
    }

    public virtual async Task<Dictionary<string, string?>> ResolveManyAsync(IEnumerable<string?> ipAddresses)
    {
        var map = new Dictionary<string, string?>();
        var pending = new List<string>();
        foreach (var ip in ipAddresses)
        {
            if (string.IsNullOrWhiteSpace(ip) || map.ContainsKey(ip))
            {
                continue;
            }

            if (IsPrivateAddress(ip))
            {
                map[ip] = "内网IP";
                continue;
            }

            map[ip] = null;
            pending.Add(ip);
        }

        if (pending.Count == 0)
        {
            return map;
        }

        var cachedPairs = await TryGetManyCacheAsync(pending);
        var cachedMap = cachedPairs.ToDictionary(x => x.Key, x => x.Value);
        var misses = new List<string>();
        foreach (var ip in pending)
        {
            if (cachedMap.TryGetValue(ip, out var item) && item != null)
            {
                map[ip] = item.Location;
            }
            else
            {
                misses.Add(ip);
            }
        }

        if (misses.Count == 0)
        {
            return map;
        }

        var toSet = new List<KeyValuePair<string, IpLocationCacheItem>>();
        foreach (var ip in misses)
        {
            var location = FormatRegion(_searcher.Search(ip));
            map[ip] = location;
            toSet.Add(new(ip, new IpLocationCacheItem { Location = location }));
        }

        await TrySetManyCacheAsync(toSet);
        return map;
    }

    private static string? FormatRegion(string? region)
    {
        if (string.IsNullOrWhiteSpace(region))
        {
            return null;
        }

        var parts = region
            .Split('|')
            .Select(x => string.IsNullOrWhiteSpace(x) || x.Trim() == "0" ? null : x.Trim())
            .Where(x => x != null)
            .ToList();

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static bool IsPrivateAddress(string ipAddress)
    {
        if (!IPAddress.TryParse(ipAddress, out var address))
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] == 10
                   || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                   || (bytes[0] == 192 && bytes[1] == 168)
                   || (bytes[0] == 169 && bytes[1] == 254);
        }

        return (bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80)
               || (bytes[0] & 0xfe) == 0xfc;
    }

    private async Task<IpLocationCacheItem?> TryGetCacheAsync(string key)
    {
        try
        {
            return await _cache.GetAsync(key);
        }
        catch
        {
            return null;
        }
    }

    private async Task TrySetCacheAsync(string key, IpLocationCacheItem item)
    {
        try
        {
            await _cache.SetAsync(key, item, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl });
        }
        catch
        {
        }
    }

    private async Task<KeyValuePair<string, IpLocationCacheItem?>[]> TryGetManyCacheAsync(List<string> keys)
    {
        try
        {
            return await _cache.GetManyAsync(keys);
        }
        catch
        {
            return [];
        }
    }

    private async Task TrySetManyCacheAsync(List<KeyValuePair<string, IpLocationCacheItem>> items)
    {
        try
        {
            await _cache.SetManyAsync(items, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl });
        }
        catch
        {
        }
    }
}
