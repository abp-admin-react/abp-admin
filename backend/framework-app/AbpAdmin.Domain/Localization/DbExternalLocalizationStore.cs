using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Volo.Abp.Caching;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Localization;
using Volo.Abp.Localization.External;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Threading;

namespace AbpAdmin.Localization;

public class DbExternalLocalizationStore : IExternalLocalizationStore, ITransientDependency
{
    private readonly ILanguageTextRepository _languageTextRepository;
    private readonly IDistributedCache<LanguageTextCacheItem> _textCache;
    private readonly IDistributedCache<string> _versionCache;
    private readonly ICancellationTokenProvider _cancellationTokenProvider;
    private readonly IOptions<AbpLocalizationOptions> _localizationOptions;
    private readonly IDataFilter<IMultiTenant> _multiTenantFilter;

    public DbExternalLocalizationStore(
        ILanguageTextRepository languageTextRepository,
        IDistributedCache<LanguageTextCacheItem> textCache,
        IDistributedCache<string> versionCache,
        ICancellationTokenProvider cancellationTokenProvider,
        IOptions<AbpLocalizationOptions> localizationOptions,
        IDataFilter<IMultiTenant> multiTenantFilter)
    {
        _languageTextRepository = languageTextRepository;
        _textCache = textCache;
        _versionCache = versionCache;
        _cancellationTokenProvider = cancellationTokenProvider;
        _localizationOptions = localizationOptions;
        _multiTenantFilter = multiTenantFilter;
    }

    public virtual LocalizationResourceBase? GetResourceOrNull(string resourceName)
    {
        return _localizationOptions.Value.Resources.Values.FirstOrDefault(x => x.ResourceName == resourceName);
    }

    public virtual async Task<LocalizationResourceBase?> GetResourceOrNullAsync(string resourceName)
    {
        return await Task.FromResult(GetResourceOrNull(resourceName));
    }

    public virtual async Task<string[]> GetResourceNamesAsync()
    {
        return await Task.FromResult(_localizationOptions.Value.Resources.Keys.ToArray());
    }

    public virtual async Task<LocalizationResourceBase[]> GetResourcesAsync()
    {
        return await Task.FromResult(_localizationOptions.Value.Resources.Values.ToArray());
    }

    public virtual async Task<Dictionary<string, string>> GetTextsAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName)
    {
        var version = await GetVersionAsync(resourceName, cultureName);
        var cacheKey = LanguageCacheKeys.LanguageTexts(tenantId, resourceName, cultureName, version);

        var cacheItem = await _textCache.GetOrAddAsync(
            cacheKey,
            async () => await GetTextsFromDatabaseAsync(tenantId, resourceName, cultureName),
            TextCacheOptions,
            token: _cancellationTokenProvider.Token);

        return cacheItem?.Texts ?? new Dictionary<string, string>();
    }

    public virtual async Task<Dictionary<string, Dictionary<string, string>>> GetManyTextsAsync(
        Guid? tenantId,
        IReadOnlyCollection<string> resourceNames,
        string cultureName)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var resources = resourceNames.Distinct(StringComparer.Ordinal).ToList();
        if (resources.Count == 0)
        {
            return result;
        }

        var versionKeys = resources.ToDictionary(
            r => r, r => LanguageCacheKeys.LanguageTextVersion(r, cultureName), StringComparer.Ordinal);
        var versions = await _versionCache.GetManyAsync(
            versionKeys.Values, token: _cancellationTokenProvider.Token);
        var versionByKey = versions.ToDictionary(x => x.Key, x => x.Value ?? "0", StringComparer.Ordinal);

        var cacheKeys = resources.ToDictionary(
            r => r,
            r => LanguageCacheKeys.LanguageTexts(
                tenantId, r, cultureName, versionByKey.GetValueOrDefault(versionKeys[r], "0")),
            StringComparer.Ordinal);
        var resourceByKey = cacheKeys.ToDictionary(x => x.Value, x => x.Key, StringComparer.Ordinal);

        var cached = await _textCache.GetOrAddManyAsync(
            cacheKeys.Values,
            async missingKeys =>
            {
                var filled = new List<KeyValuePair<string, LanguageTextCacheItem>>();
                foreach (var key in missingKeys)
                {
                    filled.Add(new KeyValuePair<string, LanguageTextCacheItem>(
                        key,
                        await GetTextsFromDatabaseAsync(tenantId, resourceByKey[key], cultureName)));
                }

                return filled;
            },
            TextCacheOptions,
            token: _cancellationTokenProvider.Token);

        foreach (var pair in cached)
        {
            result[resourceByKey[pair.Key]] = pair.Value?.Texts ?? new Dictionary<string, string>();
        }

        foreach (var resource in resources)
        {
            result.TryAdd(resource, new Dictionary<string, string>());
        }

        return result;
    }

    private static DistributedCacheEntryOptions TextCacheOptions() => new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
    };

    private async Task<string> GetVersionAsync(string resourceName, string cultureName)
    {
        return await _versionCache.GetAsync(
            LanguageCacheKeys.LanguageTextVersion(resourceName, cultureName),
            token: _cancellationTokenProvider.Token) ?? "0";
    }

    protected virtual async Task<LanguageTextCacheItem> GetTextsFromDatabaseAsync(
        Guid? tenantId,
        string resourceName,
        string cultureName)
    {
        var texts = new Dictionary<string, string>();

        List<LanguageText> hostTexts;
        using (_multiTenantFilter.Disable())
        {
            hostTexts = await _languageTextRepository.GetListAsync(null, resourceName, cultureName);
        }
        foreach (var text in hostTexts)
        {
            texts[text.Name] = text.Value;
        }

        if (tenantId.HasValue)
        {
            var tenantTexts = await _languageTextRepository.GetListAsync(tenantId, resourceName, cultureName);
            foreach (var text in tenantTexts)
            {
                texts[text.Name] = text.Value;
            }
        }

        return new LanguageTextCacheItem { Texts = texts };
    }

    public virtual async Task InvalidateCacheAsync(string resourceName, string cultureName)
    {
        await _versionCache.SetAsync(
            LanguageCacheKeys.LanguageTextVersion(resourceName, cultureName),
            Guid.NewGuid().ToString("N"),
            token: _cancellationTokenProvider.Token);
    }
}
