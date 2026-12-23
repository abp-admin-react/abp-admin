using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.TextTemplating;

namespace AbpAdmin.TextTemplates;

public class StoredTemplateContentContributor : ITemplateContentContributor, ITransientDependency
{
    private const string NoContentSentinel = "\u0000__ABPADMIN_NO_STORED_TEMPLATE__";

    private static readonly TimeSpan NoContentCacheDuration = TimeSpan.FromMinutes(1);

    private readonly IRepository<TextTemplateContent, Guid> _contentRepository;
    private readonly ICurrentTenant _currentTenant;
    private readonly IDistributedCache<string, TemplateContentCacheKey> _cache;
    private readonly IDistributedCache<string> _versionCache;
    private readonly IOptions<AbpAdminTextTemplateOptions> _options;
    private readonly ILogger<StoredTemplateContentContributor> _logger;

    public StoredTemplateContentContributor(
        IRepository<TextTemplateContent, Guid> contentRepository,
        ICurrentTenant currentTenant,
        IDistributedCache<string, TemplateContentCacheKey> cache,
        IDistributedCache<string> versionCache,
        IOptions<AbpAdminTextTemplateOptions> options,
        ILogger<StoredTemplateContentContributor> logger)
    {
        _contentRepository = contentRepository;
        _currentTenant = currentTenant;
        _cache = cache;
        _versionCache = versionCache;
        _options = options;
        _logger = logger;
    }

    public virtual async Task<string?> GetOrNullAsync(TemplateContentContributorContext context)
    {
        var tenantId = _currentTenant.Id;
        var templateName = context.TemplateDefinition.Name;
        var requestedCulture = context.Culture;

        _logger.LogDebug("[GetOrNullAsync] Template: {TemplateName}, Culture: {Culture}, Tenant: {TenantId}",
            templateName, requestedCulture ?? "null", tenantId?.ToString() ?? "host");

        var version = await _versionCache.GetAsync(TemplateContentCacheCleaner.VersionKey(tenantId, templateName)) ?? "0";
        var cacheKey = new TemplateContentCacheKey
        {
            TenantId = tenantId,
            Name = templateName,
            CultureName = requestedCulture,
            Version = version
        };

        var cachedContent = await _cache.GetAsync(cacheKey);
        if (cachedContent != null)
        {
            return cachedContent == NoContentSentinel ? null : cachedContent;
        }

        _logger.LogDebug("[GetOrNullAsync] Cache miss (version {Version}), querying database with fallback: requested -> parent -> invariant", version);

        var content = await GetContentWithFallbackAsync(tenantId, templateName, requestedCulture);
        _logger.LogDebug("[GetOrNullAsync] DB fallback resolved. Template: {TemplateName}, Culture: {Culture}, HasOverride: {HasOverride}",
            templateName, requestedCulture ?? "null", content != null);

        await _cache.SetAsync(
            cacheKey,
            content ?? NoContentSentinel,
            content == null
                ? new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = NoContentCacheDuration
                }
                : new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
                {
                    SlidingExpiration = _options.Value.ContentCacheSlidingExpiration
                });

        return content;
    }

    private async Task<string?> GetContentWithFallbackAsync(Guid? tenantId, string templateName, string? requestedCulture)
    {
        var query = await _contentRepository.GetQueryableAsync();

        if (!string.IsNullOrEmpty(requestedCulture))
        {
            var content = await GetContentAsync(query, tenantId, templateName, requestedCulture);
            if (content != null)
            {
                return content;
            }

            var parentCulture = GetParentCulture(requestedCulture);
            if (!string.IsNullOrEmpty(parentCulture) && parentCulture != requestedCulture)
            {
                content = await GetContentAsync(query, tenantId, templateName, parentCulture);
                if (content != null)
                {
                    return content;
                }
            }
        }

        return await GetContentAsync(query, tenantId, templateName, null);
    }

    private async Task<string?> GetContentAsync(
        IQueryable<TextTemplateContent> query,
        Guid? tenantId,
        string templateName,
        string? cultureName)
    {
        _logger.LogDebug("[GetContentAsync] Querying: Tenant={TenantId}, Name={Name}, Culture={Culture}",
            tenantId?.ToString() ?? "null", templateName, cultureName ?? "null");

        var stored = await _contentRepository.AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.TenantId == tenantId && x.Name == templateName && x.CultureName == cultureName));

        return stored?.Content;
    }

    private static string? GetParentCulture(string cultureName)
    {
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            return culture.Parent?.Name;
        }
        catch
        {
            return null;
        }
    }
}
