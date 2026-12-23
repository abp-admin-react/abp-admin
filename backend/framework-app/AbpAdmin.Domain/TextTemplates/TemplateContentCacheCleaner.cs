using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace AbpAdmin.TextTemplates;

public class TemplateContentCacheCleaner : ITransientDependency
{
    private readonly IDistributedCache<string> _versionCache;
    private readonly ICurrentTenant _currentTenant;
    private readonly IOptions<AbpAdminTextTemplateOptions> _options;

    public TemplateContentCacheCleaner(
        IDistributedCache<string> versionCache,
        ICurrentTenant currentTenant,
        IOptions<AbpAdminTextTemplateOptions> options)
    {
        _versionCache = versionCache;
        _currentTenant = currentTenant;
        _options = options;
    }

    public virtual async Task ClearCacheAsync(string templateName)
    {
        await _versionCache.SetAsync(
            VersionKey(_currentTenant.Id, templateName),
            Guid.NewGuid().ToString("N"),
            new DistributedCacheEntryOptions
            {
                SlidingExpiration = _options.Value.ContentCacheSlidingExpiration
            });
    }

    public static string VersionKey(Guid? tenantId, string templateName)
        => $"AbpAdmin:TemplateContent:Version:{tenantId?.ToString() ?? "host"}:{templateName}";
}
