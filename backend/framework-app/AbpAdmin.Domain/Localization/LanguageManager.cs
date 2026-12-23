using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Caching;
using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;
using Volo.Abp.Localization;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Localization;

public class LanguageManager : DomainService
{
    private readonly ILanguageRepository _languageRepository;
    private readonly ISettingManager _settingManager;
    private readonly IOptions<AbpLocalizationOptions> _localizationOptions;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IDistributedCache<LanguageCacheItem> _languageCache;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public LanguageManager(
        ILanguageRepository languageRepository,
        ISettingManager settingManager,
        IOptions<AbpLocalizationOptions> localizationOptions,
        IGuidGenerator guidGenerator,
        IDistributedCache<LanguageCacheItem> languageCache,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _languageRepository = languageRepository;
        _settingManager = settingManager;
        _localizationOptions = localizationOptions;
        _guidGenerator = guidGenerator;
        _languageCache = languageCache;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task SetDefaultLanguageAsync(Guid languageId)
    {
        var language = await _languageRepository.GetAsync(languageId);

        if (!language.IsEnabled)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.CannotSetDisabledLanguageAsDefault)
                .WithData("CultureName", language.CultureName);
        }

        var currentDefault = await _languageRepository.GetDefaultAsync();
        if (currentDefault != null && currentDefault.Id != languageId)
        {
            currentDefault.IsDefault = false;
            await _languageRepository.UpdateAsync(currentDefault);
        }

        language.IsDefault = true;
        await _languageRepository.UpdateAsync(language);

        await _settingManager.SetForCurrentTenantAsync(
            LocalizationSettingNames.DefaultLanguage,
            language.CultureName);
    }

    public virtual async Task<int> SyncMissingFromStaticAsync(bool markDefaultIfNone)
    {
        var staticLanguages = _localizationOptions.Value.Languages;
        var existingLanguages = await _languageRepository.GetListAsync();
        var existingCultureNames = existingLanguages.Select(x => x.CultureName).ToHashSet();

        var inserted = 0;
        var hasDefault = existingLanguages.Any(x => x.IsDefault);
        foreach (var languageInfo in staticLanguages)
        {
            if (existingCultureNames.Contains(languageInfo.CultureName))
            {
                continue;
            }

            var isDefault = markDefaultIfNone && !hasDefault && languageInfo.CultureName == "zh-Hans";

            await _languageRepository.InsertAsync(new Language(
                _guidGenerator.Create(),
                languageInfo.CultureName,
                languageInfo.UiCultureName,
                languageInfo.DisplayName,
                flagIcon: null,
                isEnabled: true,
                isDefault: isDefault));

            if (isDefault)
            {
                hasDefault = true;
            }

            inserted++;
        }

        if (inserted > 0)
        {
            var unitOfWork = _unitOfWorkManager.Current;
            if (unitOfWork != null)
            {
                unitOfWork.OnCompleted(async () =>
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
            else
            {
                await _languageCache.RemoveAsync(LanguageCacheKeys.AllLanguages);
            }
        }

        return inserted;
    }

    public virtual async Task ValidateCreateAsync(string cultureName)
    {
        if (await _languageRepository.ExistsAsync(cultureName))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.LanguageAlreadyExists)
                .WithData("CultureName", cultureName);
        }
    }

    public virtual async Task ValidateUpdateAsync(Language language, string? newCultureName, string? newUiCultureName)
    {
        if (newCultureName != null && newCultureName != language.CultureName)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.CannotModifyCultureName)
                .WithData("Field", "CultureName");
        }

        if (newUiCultureName != null && newUiCultureName != language.UiCultureName)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.CannotModifyCultureName)
                .WithData("Field", "UiCultureName");
        }

        await Task.CompletedTask;
    }

    public virtual Task ValidateDeleteAsync(Language language) =>
        ValidateNotDefaultAsync(language, AbpAdminDomainErrorCodes.Localization.CannotDeleteDefaultLanguage);

    public virtual Task ValidateDisableAsync(Language language) =>
        ValidateNotDefaultAsync(language, AbpAdminDomainErrorCodes.Localization.CannotDisableDefaultLanguage);

    private static async Task ValidateNotDefaultAsync(Language language, string errorCode)
    {
        if (language.IsDefault)
        {
            throw new BusinessException(errorCode).WithData("CultureName", language.CultureName);
        }

        await Task.CompletedTask;
    }
}
