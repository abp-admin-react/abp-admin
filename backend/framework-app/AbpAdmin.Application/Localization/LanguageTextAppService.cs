using AbpAdmin.Grids;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Localization;

namespace AbpAdmin.Localization;

[Authorize(AbpAdminPermissions.LanguageTexts.Default)]
public class LanguageTextAppService : ApplicationService, ILanguageTextAppService
{
    private readonly ILanguageTextRepository _languageTextRepository;
    private readonly DbExternalLocalizationStore _localizationStore;
    private readonly StaticLocalizationTextProvider _staticTextProvider;
    private readonly IOptions<AbpLocalizationOptions> _localizationOptions;

    public LanguageTextAppService(
        ILanguageTextRepository languageTextRepository,
        DbExternalLocalizationStore localizationStore,
        StaticLocalizationTextProvider staticTextProvider,
        IOptions<AbpLocalizationOptions> localizationOptions)
    {
        _languageTextRepository = languageTextRepository;
        _localizationStore = localizationStore;
        _staticTextProvider = staticTextProvider;
        _localizationOptions = localizationOptions;
    }

    /// <summary>合并静态文本和覆盖值。省略资源名时查询所有注册资源，未翻译按生效值判断。</summary>
    public virtual Task<PagedResultDto<LanguageTextDto>> GetListAsync(GetLanguageTextsInput input) =>
        ReadTextsAsync(input, null);

    public virtual Task<PagedResultDto<LanguageTextDto>> QueryAsync(string cultureName, string? baseCultureName, bool onlyEmpty, GridQueryInput input) =>
        ReadTextsAsync(new GetLanguageTextsInput { CultureName = cultureName, BaseCultureName = baseCultureName, OnlyEmpty = onlyEmpty }, input);

    private async Task<PagedResultDto<LanguageTextDto>> ReadTextsAsync(GetLanguageTextsInput input, GridQueryInput? gridInput)
    {
        if (!string.IsNullOrWhiteSpace(input.ResourceName) && IsClientStaticResource(input.ResourceName))
        {
            return new PagedResultDto<LanguageTextDto>(0, new List<LanguageTextDto>());
        }

        var resourceNames = string.IsNullOrWhiteSpace(input.ResourceName)
            ? _localizationOptions.Value.Resources.Keys.Where(name => !IsClientStaticResource(name)).ToList()
            : new List<string> { input.ResourceName };

        var effectiveOverridesByResource = await _localizationStore.GetManyTextsAsync(
            CurrentTenant.Id, resourceNames, input.CultureName);
        var staticTextsByResource = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var resource in resourceNames)
        {
            staticTextsByResource[resource] = await _staticTextProvider.GetTextsAsync(resource, input.CultureName);
        }

        var baseTextsByResource = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(input.BaseCultureName))
        {
            var baseOverrides = input.BaseCultureName == input.CultureName
                ? effectiveOverridesByResource
                : await _localizationStore.GetManyTextsAsync(
                    CurrentTenant.Id, resourceNames, input.BaseCultureName);

            foreach (var resource in resourceNames)
            {
                baseTextsByResource[resource] = MergeEffectiveTexts(
                    await _staticTextProvider.GetTextsAsync(
                        resource, input.BaseCultureName, includeDefaultCultureFallback: true),
                    baseOverrides.GetValueOrDefault(
                        resource, new Dictionary<string, string>(StringComparer.Ordinal)));
            }
        }

        var contextOverrideNamesByResource = await GetContextOverrideNamesAsync(
            resourceNames, input.CultureName);

        IEnumerable<LanguageTextDto> rows = resourceNames.SelectMany(resource =>
        {
            var staticTexts = staticTextsByResource[resource];
            var effectiveOverrides = effectiveOverridesByResource[resource];
            var baseTexts = baseTextsByResource.GetValueOrDefault(
                resource, new Dictionary<string, string>(StringComparer.Ordinal));
            var contextNames = contextOverrideNamesByResource.GetValueOrDefault(
                resource, new HashSet<string>(StringComparer.Ordinal));

            return staticTexts.Keys
                .Union(effectiveOverrides.Keys, StringComparer.Ordinal)
                .Select(name =>
                {
                    var hasEffectiveOverride = effectiveOverrides.TryGetValue(name, out var overrideValue);
                    return new LanguageTextDto
                    {
                        ResourceName = resource,
                        CultureName = input.CultureName,
                        Name = name,
                        Value = hasEffectiveOverride
                            ? overrideValue!
                            : staticTexts.GetValueOrDefault(name, string.Empty),
                        BaseValue = baseTexts.TryGetValue(name, out var baseValue) ? baseValue : null,
                        IsOverridden = contextNames.Contains(name),
                        IsReadOnly = IsClientStaticResource(resource),
                    };
                });
        });

        var filtered = ApplyFilter(rows, input).ToList();

        if (gridInput != null)
        {
            var grid = new GridQueryDefinition<LanguageTextDto>()
                .SearchableField("resourceName", x => x.ResourceName)
                .SearchableField("name", x => x.Name)
                .SearchableField("value", x => x.Value)
                .SearchableField("baseValue", x => x.BaseValue);
            var matches = grid.Filter(filtered.AsQueryable(), gridInput).ToList();
            var ordered = grid.OrderBy(matches.AsQueryable(), gridInput, "resourceName", false, x => x.Name)
                .ThenBy(x => x.ResourceName);
            return new PagedResultDto<LanguageTextDto>(matches.Count,
                ordered.Skip(gridInput.SkipCount).Take(gridInput.MaxResultCount).ToList());
        }

        return new PagedResultDto<LanguageTextDto>(
            filtered.Count,
            ApplySorting(filtered, input.Sorting)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList());
    }

    private static readonly Dictionary<string, (Func<LanguageTextDto, string?> Selector, StringComparer Comparer)>
        SortKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            ["resourceName"] = (x => x.ResourceName, StringComparer.Ordinal),
            ["name"] = (x => x.Name, StringComparer.Ordinal),
            ["value"] = (x => x.Value, StringComparer.Ordinal),
            ["baseValue"] = (x => x.BaseValue, StringComparer.Ordinal),
        };

    private static IEnumerable<LanguageTextDto> ApplySorting(List<LanguageTextDto> rows, string? sorting)
    {
        IOrderedEnumerable<LanguageTextDto>? ordered = null;
        if (!string.IsNullOrWhiteSpace(sorting))
        {
            foreach (var token in sorting.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = token.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 || !SortKeys.TryGetValue(parts[0], out var key))
                {
                    continue;
                }

                var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
                ordered = ordered == null
                    ? (descending
                        ? rows.OrderByDescending(key.Selector, key.Comparer)
                        : rows.OrderBy(key.Selector, key.Comparer))
                    : (descending
                        ? ordered.ThenByDescending(key.Selector, key.Comparer)
                        : ordered.ThenBy(key.Selector, key.Comparer));
            }
        }

        return ordered ?? rows.OrderBy(x => x.ResourceName, StringComparer.Ordinal)
            .ThenBy(x => x.Name, StringComparer.Ordinal);
    }

    private async Task<Dictionary<string, HashSet<string>>> GetContextOverrideNamesAsync(
        List<string> resourceNames, string cultureName)
    {
        var query = await _languageTextRepository.GetQueryableAsync();
        var overrideRows = await AsyncExecuter.ToListAsync(
            query.Where(x => x.CultureName == cultureName && resourceNames.Contains(x.ResourceName))
                .Select(x => new { x.ResourceName, x.Name }));

        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var row in overrideRows)
        {
            if (!result.TryGetValue(row.ResourceName, out var names))
            {
                names = new HashSet<string>(StringComparer.Ordinal);
                result[row.ResourceName] = names;
            }

            names.Add(row.Name);
        }

        return result;
    }

    private static LanguageTextDto ToOverrideRowDto(LanguageText x)
    {
        return new LanguageTextDto
        {
            Id = x.Id,
            ResourceName = x.ResourceName,
            CultureName = x.CultureName,
            Name = x.Name,
            Value = x.Value,
            IsOverridden = true,
            IsReadOnly = false
        };
    }

    private static IEnumerable<LanguageTextDto> ApplyFilter(
        IEnumerable<LanguageTextDto> rows, GetLanguageTextsInput input)
    {
        if (!string.IsNullOrWhiteSpace(input.Filter))
        {
            rows = rows.Where(x => x.Name.Contains(input.Filter, StringComparison.OrdinalIgnoreCase)
                || x.Value.Contains(input.Filter, StringComparison.OrdinalIgnoreCase));
        }

        if (input.OnlyEmpty)
        {
            rows = rows.Where(x => string.IsNullOrEmpty(x.Value));
        }

        return rows;
    }

    private static Dictionary<string, string> MergeEffectiveTexts(
        Dictionary<string, string> staticTexts, Dictionary<string, string> overrides)
    {
        var merged = new Dictionary<string, string>(staticTexts, StringComparer.Ordinal);
        foreach (var (name, value) in overrides)
        {
            merged[name] = value;
        }

        return merged;
    }

    [Authorize(AbpAdminPermissions.LanguageTexts.Edit)]
    public virtual async Task<LanguageTextDto> UpdateAsync(UpdateLanguageTextDto input)
    {
        if (!_localizationOptions.Value.Resources.ContainsKey(input.ResourceName))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.UnknownResourceName);
        }

        if (IsClientStaticResource(input.ResourceName))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.ClientErrorResourceReadOnly);
        }

        try
        {
            _ = CultureInfo.GetCultureInfo(input.CultureName);
        }
        catch (CultureNotFoundException)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.InvalidCultureName);
        }

        var text = await _languageTextRepository.FindAsync(
            CurrentTenant.Id, input.ResourceName, input.CultureName, input.Name);

        if (text == null)
        {
            text = new LanguageText(
                GuidGenerator.Create(),
                CurrentTenant.Id,
                input.ResourceName,
                input.CultureName,
                input.Name,
                input.Value);

            await _languageTextRepository.InsertAsync(text);
        }
        else
        {
            text.SetValue(input.Value);
            await _languageTextRepository.UpdateAsync(text);
        }

        UnitOfWorkManager.Current!.OnCompleted(() => TryInvalidateCacheAsync(input.ResourceName, input.CultureName));

        return ToOverrideRowDto(text);
    }

    /// <summary>删除当前宿主或租户的文本覆盖，回退到上层覆盖或静态文本。</summary>
    [Authorize(AbpAdminPermissions.LanguageTexts.Edit)]
    public virtual async Task RestoreToDefaultAsync(string resourceName, string cultureName, string name)
    {
        if (IsClientStaticResource(resourceName))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Localization.ClientErrorResourceReadOnly);
        }

        await _languageTextRepository.DeleteAsync(CurrentTenant.Id, resourceName, cultureName, name);

        UnitOfWorkManager.Current!.OnCompleted(() => TryInvalidateCacheAsync(resourceName, cultureName));
    }

    private async Task TryInvalidateCacheAsync(string resourceName, string cultureName)
    {
        try
        {
            await _localizationStore.InvalidateCacheAsync(resourceName, cultureName);
        }
        catch (Exception e)
        {
            Logger.LogWarning(e, "本地化缓存失效失败，Resource={Resource}, Culture={Culture}",
                resourceName, cultureName);
        }
    }

    /// <summary>列出可筛选的已注册资源名。</summary>
    public virtual async Task<ListResultDto<string>> GetResourceNamesAsync()
    {
        var resourceNames = _localizationOptions.Value.Resources.Keys
            .Where(name => !IsClientStaticResource(name))
            .ToList();
        return await Task.FromResult(new ListResultDto<string>(resourceNames));
    }

    private bool IsClientStaticResource(string resourceName)
    {
        return _localizationOptions.Value.Resources.TryGetValue(resourceName, out var resource)
               && resource is LocalizationResource localizationResource
               && typeof(IClientStaticResource).IsAssignableFrom(localizationResource.ResourceType);
    }
}
