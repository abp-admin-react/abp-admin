using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Caching;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.Captcha;

[Serializable]
[IgnoreMultiTenancy]
public class CaptchaCodeCacheItem
{
    public string CodeHash { get; set; } = default!;

    public static string ComputeHash(string code)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant()));
        return Convert.ToHexString(bytes);
    }
}

public class ImageCaptchaManager : Volo.Abp.Domain.Services.DomainService
{
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(5);

    private readonly IDistributedCache<CaptchaCodeCacheItem> _cache;

    public ImageCaptchaManager(IDistributedCache<CaptchaCodeCacheItem> cache)
    {
        _cache = cache;
    }

    public virtual async Task RememberAsync(Guid id, string code, TimeSpan? lifetime = null)
    {
        await _cache.SetAsync(
            CalculateCacheKey(id),
            new CaptchaCodeCacheItem { CodeHash = CaptchaCodeCacheItem.ComputeHash(code) },
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = lifetime ?? DefaultLifetime
            });
    }

    public virtual async Task<bool> ValidateAndConsumeAsync(Guid id, string? code)
    {
        var key = CalculateCacheKey(id);
        var item = await _cache.GetAsync(key);
        if (item == null)
        {
            return false;
        }

        await _cache.RemoveAsync(key);

        return string.Equals(
            item.CodeHash,
            CaptchaCodeCacheItem.ComputeHash(code ?? string.Empty),
            StringComparison.Ordinal);
    }

    public static string CalculateCacheKey(Guid id)
    {
        return "captcha:image:" + id.ToString("N");
    }
}
