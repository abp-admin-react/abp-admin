using AbpAdmin.Grids;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Caching;

namespace AbpAdmin.Localization;

[Authorize(AbpAdminPermissions.Languages.Default)]
public class LanguageAppService : ApplicationService, ILanguageAppService
{
    private readonly ILanguageRepository _languageRepository;
    private readonly LanguageManager _languageManager;
    private readonly IDistributedCache<LanguageCacheItem> _languageCache;

    public LanguageAppService(
        ILanguageRepository languageRepository,
        LanguageManager languageManager,
        IDistributedCache<LanguageCacheItem> languageCache)
    {
        _languageRepository = languageRepository;
        _languageManager = languageManager;
        _languageCache = languageCache;
    }

    public virtual async Task<PagedResultDto<LanguageDto>> QueryAsync(GridQueryInput input)
    {
        var rows = await _languageRepository.GetQueryableAsync();
        var grid = new GridQueryDefinition<Language>()
            .SearchableField("displayName", x => x.DisplayName)
            .SearchableField("cultureName", x => x.CultureName)
            .SearchableField("uiCultureName", x => x.UiCultureName)
            .SearchableField("flagIcon", x => x.FlagIcon)
            .Field("isEnabled", x => x.IsEnabled)
            .Field("isDefault", x => x.IsDefault);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "displayName", false, x => x.Id,
            x => ObjectMapper.Map<Language, LanguageDto>(x));
        return new PagedResultDto<LanguageDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<ListResultDto<LanguageDto>> GetListAsync()
    {
        var languages = await _languageRepository.GetListAsync();
        return new ListResultDto<LanguageDto>(
            ObjectMapper.Map<List<Language>, List<LanguageDto>>(languages));
    }

    public virtual async Task<LanguageDto> GetAsync(Guid id)
    {
        var language = await _languageRepository.GetAsync(id);
        return ObjectMapper.Map<Language, LanguageDto>(language);
    }

    [Authorize(AbpAdminPermissions.Languages.Create)]
    public virtual async Task<LanguageDto> CreateAsync(CreateLanguageDto input)
    {
        await _languageManager.ValidateCreateAsync(input.CultureName);

        var language = new Language(
            GuidGenerator.Create(),
            input.CultureName,
            input.UiCultureName,
            input.DisplayName,
            input.FlagIcon,
            input.IsEnabled,
            isDefault: false);

        await _languageRepository.InsertAsync(language);

        ClearLanguageListCacheAfterCommit();

        return ObjectMapper.Map<Language, LanguageDto>(language);
    }

    [Authorize(AbpAdminPermissions.Languages.Update)]
    public virtual async Task<LanguageDto> UpdateAsync(Guid id, UpdateLanguageDto input)
    {
        var language = await _languageRepository.GetAsync(id);

        await _languageManager.ValidateUpdateAsync(language, null, null);

        if (!input.IsEnabled && language.IsEnabled)
        {
            await _languageManager.ValidateDisableAsync(language);
        }

        language.DisplayName = input.DisplayName;
        language.FlagIcon = input.FlagIcon;
        language.IsEnabled = input.IsEnabled;

        await _languageRepository.UpdateAsync(language);

        ClearLanguageListCacheAfterCommit();

        return ObjectMapper.Map<Language, LanguageDto>(language);
    }

    [Authorize(AbpAdminPermissions.Languages.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        var language = await _languageRepository.GetAsync(id);

        await _languageManager.ValidateDeleteAsync(language);

        await _languageRepository.DeleteAsync(language);

        ClearLanguageListCacheAfterCommit();
    }

    [Authorize(AbpAdminPermissions.Languages.ChangeDefault)]
    public virtual async Task SetAsDefaultAsync(Guid id)
    {
        await _languageManager.SetDefaultLanguageAsync(id);

        ClearLanguageListCacheAfterCommit();
    }

    private void ClearLanguageListCacheAfterCommit()
    {
        UnitOfWorkManager.Current!.OnCompleted(async () =>
        {
            try
            {
                await _languageCache.RemoveAsync(LanguageCacheKeys.AllLanguages);
            }
            catch (Exception e)
            {
                Logger.LogWarning(e, "语言列表缓存清除失败，切换器最长 30 分钟保持旧值");
            }
        });
    }
}
