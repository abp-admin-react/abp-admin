using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.Caching;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Localization;
using Volo.Abp.Threading;

namespace AbpAdmin.Localization;

public class DbLanguageProvider : ILanguageProvider, ITransientDependency
{
    private readonly IOptions<AbpLocalizationOptions> _localizationOptions;
    private readonly ILanguageRepository _languageRepository;
    private readonly IDistributedCache<LanguageCacheItem> _languageCache;
    private readonly ICancellationTokenProvider _cancellationTokenProvider;

    public DbLanguageProvider(
        IOptions<AbpLocalizationOptions> localizationOptions,
        ILanguageRepository languageRepository,
        IDistributedCache<LanguageCacheItem> languageCache,
        ICancellationTokenProvider cancellationTokenProvider)
    {
        _localizationOptions = localizationOptions;
        _languageRepository = languageRepository;
        _languageCache = languageCache;
        _cancellationTokenProvider = cancellationTokenProvider;
    }

    public virtual async Task<IReadOnlyList<Volo.Abp.Localization.LanguageInfo>> GetLanguagesAsync()
    {
        var cacheItem = await _languageCache.GetOrAddAsync(
            LanguageCacheKeys.AllLanguages,
            async () => await GetLanguagesFromDatabaseAsync(),
            () => new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = System.TimeSpan.FromMinutes(30)
            },
            token: _cancellationTokenProvider.Token);

        if (cacheItem?.Languages == null || cacheItem.Languages.Count == 0)
        {
            return _localizationOptions.Value.Languages;
        }

        return cacheItem.Languages
            .Where(x => x.IsEnabled)
            .Select(x => new Volo.Abp.Localization.LanguageInfo(x.CultureName, x.UiCultureName, x.DisplayName))
            .ToList();
    }

    protected virtual async Task<LanguageCacheItem> GetLanguagesFromDatabaseAsync()
    {
        var languages = await _languageRepository.GetListAsync();
        return new LanguageCacheItem
        {
            Languages = languages.Select(x => new LanguageInfo
            {
                CultureName = x.CultureName,
                UiCultureName = x.UiCultureName,
                DisplayName = x.DisplayName,
                FlagIcon = x.FlagIcon,
                IsEnabled = x.IsEnabled,
                IsDefault = x.IsDefault
            }).ToList()
        };
    }
}
