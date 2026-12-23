using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.Abp.DataDictionary;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
namespace AbpAdmin.DataDictionaries;

/// <summary>登录用户可按编码读取字典视图，管理列表和修改需要模块权限。</summary>
[Authorize]
public class DataDictionaryViewAppService : AbpAdminAppService, IDataDictionaryViewAppService
{
    private readonly IDataDictionaryRepository _dataDictionaryRepository;
    private readonly IDataDictionaryManager _dataDictionaryManager;
    private readonly IRepository<DataDictionaryItemMeta, Guid> _metaRepository;
    private readonly DataDictionaryItemMetaManager _metaManager;

    public DataDictionaryViewAppService(
        IDataDictionaryRepository dataDictionaryRepository,
        IDataDictionaryManager dataDictionaryManager,
        IRepository<DataDictionaryItemMeta, Guid> metaRepository,
        DataDictionaryItemMetaManager metaManager)
    {
        _dataDictionaryRepository = dataDictionaryRepository;
        _dataDictionaryManager = dataDictionaryManager;
        _metaRepository = metaRepository;
        _metaManager = metaManager;
    }

    [RemoteService(false)]
    [Authorize(EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary.Default)]
    public virtual async Task<PagedResultDto<DataDictionaryListItemDto>> QueryAsync(GridQueryInput input)
    {
        var rows = await _dataDictionaryRepository.GetQueryableAsync();
        var grid = new GridQueryDefinition<DataDictionary>()
            .SearchableField("code", x => x.Code)
            .SearchableField("displayText", x => x.DisplayText)
            .SearchableField("description", x => x.Description)
            .Field("isStatic", x => x.IsStatic);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "code", false, x => x.Id,
            d => new DataDictionaryListItemDto
            {
                Id = d.Id, Code = d.Code, DisplayText = d.DisplayText, Description = d.Description, IsStatic = d.IsStatic
            });
        return new PagedResultDto<DataDictionaryListItemDto>(page.TotalCount, page.Items);
    }

    /// <inheritdoc />
    [RemoteService(false)]
    [Authorize(EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary.Default)]
    public virtual async Task<PagedResultDto<DataDictionaryListItemDto>> GetListAsync(PagedResultRequestDto input)
    {
        var totalCount = await _dataDictionaryRepository.GetCountAsync();
        var dicts = await _dataDictionaryRepository.GetPagedListAsync(
            input.SkipCount, input.MaxResultCount, "Code", includeDetails: false);

        return new PagedResultDto<DataDictionaryListItemDto>(
            totalCount,
            dicts
                .Select(d => new DataDictionaryListItemDto
                {
                    Id = d.Id,
                    Code = d.Code,
                    DisplayText = d.DisplayText,
                    Description = d.Description,
                    IsStatic = d.IsStatic
                })
                .ToList());
    }

    /// <inheritdoc />
    [RemoteService(false)]
    public virtual async Task<DataDictionaryViewDto?> GetAsync(string code)
    {
        var dict = await _dataDictionaryRepository.FindAsync(d => d.Code == code);
        if (dict == null)
        {
            return null;
        }

        var metas = await _metaRepository.GetListAsync(x => x.DictionaryCode == code);
        var metaByItemCode = metas.ToDictionary(x => x.ItemCode, StringComparer.Ordinal);

        return new DataDictionaryViewDto
        {
            Code = dict.Code,
            DisplayText = dict.DisplayText,
            Description = dict.Description,
            IsStatic = dict.IsStatic,
            Items = dict.Items
                .Select(item => new DataDictionaryItemViewDto
                {
                    Code = item.Code,
                    DisplayText = item.DisplayText,
                    Description = item.Description,
                    IsStatic = item.IsStatic,
                    TagType = metaByItemCode.GetValueOrDefault(item.Code)?.TagType,
                    Order = metaByItemCode.GetValueOrDefault(item.Code)?.Order ?? int.MaxValue
                })
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Code, StringComparer.Ordinal)
                .ToList()
        };
    }

    /// <inheritdoc />
    [RemoteService(false)]
    [Authorize(EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary.Create)]
    public virtual async Task<DataDictionaryViewDto> CreateAsync(CreateDataDictionaryInput input)
    {
        var existing = await _dataDictionaryRepository.FindAsync(d => d.Code == input.Code);
        if (existing != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryCodeAlreadyExists)
                .WithData("DictionaryCode", input.Code);
        }

        var dict = new DataDictionary(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            input.Code,
            input.DisplayText,
            input.Description,
            new List<DataDictionaryItem>(),
            isStatic: false);
        await _dataDictionaryManager.CreateAsync(dict);

        await CurrentUnitOfWork!.SaveChangesAsync();

        return await GetAsync(input.Code)
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryNotFound)
                .WithData("DictionaryCode", input.Code);
    }

    /// <inheritdoc />
    [RemoteService(false)]
    [Authorize(EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary.Delete)]
    public virtual async Task DeleteAsync(string code)
    {
        var dict = await _dataDictionaryRepository.FindAsync(d => d.Code == code);
        if (dict == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryNotFound)
                .WithData("DictionaryCode", code);
        }

        if (dict.IsStatic)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.StaticStructureLocked)
                .WithData("DictionaryCode", code);
        }

        await _dataDictionaryRepository.DeleteAsync(dict);

        await _metaManager.DeleteAllForDictionaryAsync(code);
    }

    /// <inheritdoc />
    [RemoteService(false)]
    [Authorize(EasyAbp.Abp.DataDictionary.Permissions.DataDictionaryPermissions.DataDictionary.Update)]
    public virtual async Task<DataDictionaryViewDto> SaveItemsAsync(
        string dictionaryCode, SaveDataDictionaryItemsInput input)
    {
        var invalidTag = input.Items.FirstOrDefault(x => !DataDictionaryTagTypes.IsValid(x.TagType));
        if (invalidTag != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.InvalidTagType)
                .WithData("TagType", invalidTag.TagType!);
        }

        var duplicateCode = input.Items
            .GroupBy(x => x.Code, StringComparer.Ordinal)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicateCode != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DuplicateItemCode)
                .WithData("DictionaryCode", dictionaryCode)
                .WithData("Code", duplicateCode.Key);
        }

        var dict = await _dataDictionaryRepository.FindAsync(d => d.Code == dictionaryCode);
        if (dict == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryNotFound)
                .WithData("DictionaryCode", dictionaryCode);
        }

        var inputCodes = input.Items.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);
        var existingCodes = dict.Items.Select(x => x.Code).ToHashSet(StringComparer.Ordinal);

        if (dict.IsStatic && !inputCodes.SetEquals(existingCodes))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.StaticStructureLocked)
                .WithData("DictionaryCode", dictionaryCode);
        }

        dict.SetContent(input.DisplayText, input.Description ?? string.Empty);

        foreach (var item in input.Items)
        {
            dict.AddOrUpdateItem(item.Code, item.DisplayText, item.Description ?? string.Empty, isStatic: false);
        }

        if (!dict.IsStatic)
        {
            dict.Items.RemoveAll(x => !inputCodes.Contains(x.Code) && !x.IsStatic);
        }

        await _dataDictionaryRepository.UpdateAsync(dict);

        var order = 0;
        var saveItems = input.Items
            .Select(item => new DataDictionaryItemMetaSaveItem(item.Code, item.TagType, order++))
            .ToList();
        await _metaManager.SaveForDictionaryAsync(dictionaryCode, saveItems, dict.Items.Select(x => x.Code));

        await CurrentUnitOfWork!.SaveChangesAsync();

        return await GetAsync(dictionaryCode)
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.DataDictionaries.DictionaryNotFound)
                .WithData("DictionaryCode", dictionaryCode);
    }
}
