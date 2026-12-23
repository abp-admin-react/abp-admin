using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Menus;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp;

namespace AbpAdmin.Tenants;

/// <summary>宿主从全局菜单模板选择菜单并管理租户套餐。</summary>
[Authorize(AbpAdminPermissions.TenantPackages.Default)]
public class TenantPackageAppService : AbpAdminAppService, ITenantPackageAppService
{
    private readonly IRepository<TenantPackage, Guid> _packageRepository;
    private readonly IRepository<Menu, Guid> _menuRepository;
    private readonly IDataFilter _dataFilter;

    public TenantPackageAppService(
        IRepository<TenantPackage, Guid> packageRepository,
        IRepository<Menu, Guid> menuRepository,
        IDataFilter dataFilter)
    {
        _packageRepository = packageRepository;
        _menuRepository = menuRepository;
        _dataFilter = dataFilter;
    }

    private async Task<IQueryable<TenantPackageDto>> SummariesAsync()
    {
        var packages = await _packageRepository.GetQueryableAsync();
        return packages.Select(x => new TenantPackageDto
        {
            Id = x.Id, Name = x.Name, Remark = x.Remark, MenuCount = x.Menus.Count
        });
    }

    /// <summary>按后台列表列条件读取套餐摘要，保留菜单数量筛选和稳定顺序。</summary>
    /// <param name="input">经过列表规则校验的筛选、排序和分页参数。</param>
    /// <returns>当前页和符合条件的套餐总数。</returns>
    public virtual async Task<PagedResultDto<TenantPackageDto>> QueryAsync(GridQueryInput input)
    {
        EnsureHostSide();
        var query = await SummariesAsync();
        var grid = new GridQueryDefinition<TenantPackageDto>()
            .SearchableField("name", x => x.Name)
            .Field("menuCount", x => x.MenuCount)
            .SearchableField("remark", x => x.Remark);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "name", false, x => x.Id, x => x);
        return new(page.TotalCount, page.Items);
    }

    /// <summary>查找可选套餐，先搜索完整目录再分页，空套餐也要返回以便标记为不可选。</summary>
    /// <param name="input">可选名称片段和分页条件。</param>
    /// <returns>按名称和 ID 稳定排序的套餐摘要。</returns>
    public virtual async Task<PagedResultDto<TenantPackageDto>> GetListAsync(TenantPackageListInput input)
    {
        EnsureHostSide();

        var query = await SummariesAsync();
        var filter = input.Filter?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(filter))
            query = query.Where(x => x.Name.ToLower().Contains(filter));

        var total = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip(input.SkipCount).Take(input.MaxResultCount));
        return new PagedResultDto<TenantPackageDto>(total, items);
    }

    public virtual async Task<TenantPackageDto> GetAsync(Guid id)
    {
        EnsureHostSide();
        return ToDto(await GetPackageAsync(id));
    }

    [Authorize(AbpAdminPermissions.TenantPackages.Create)]
    public virtual async Task<TenantPackageDto> CreateAsync(TenantPackageCreateDto input)
    {
        EnsureHostSide();
        await EnsureNameUniqueAsync(input.Name);

        var package = new TenantPackage(GuidGenerator.Create(), input.Name, input.Remark);
        await _packageRepository.InsertAsync(package, autoSave: true);
        return ToDto(package);
    }

    [Authorize(AbpAdminPermissions.TenantPackages.Update)]
    public virtual async Task<TenantPackageDto> UpdateAsync(Guid id, TenantPackageUpdateDto input)
    {
        EnsureHostSide();
        var package = await GetPackageAsync(id);
        if (package.Name != input.Name)
        {
            await EnsureNameUniqueAsync(input.Name, excludeId: id);
            package.SetName(input.Name);
        }

        package.Remark = input.Remark;
        await _packageRepository.UpdateAsync(package, autoSave: true);
        return ToDto(package);
    }

    [Authorize(AbpAdminPermissions.TenantPackages.Delete)]
    [OperationLog("租户套餐", "删除套餐", BizNo = "{{id}}", Success = "删除了租户套餐「{{tenantPackage(id)}}」")]
    public virtual async Task DeleteAsync(Guid id)
    {
        EnsureHostSide();
        var package = await GetPackageAsync(id);
        await _packageRepository.DeleteAsync(package);
    }

    public virtual async Task<TenantPackageMenuSelectionDto> GetMenuSelectionAsync(Guid id)
    {
        EnsureHostSide();
        var package = await GetPackageAsync(id);

        var templateMenus = await GetHostTemplateMenusAsync();

        var roots = MenuTreeBuilder.Build(templateMenus);

        return new TenantPackageMenuSelectionDto
        {
            Tree = roots,
            CheckedMenuIds = package.Menus.Select(x => x.TemplateMenuId).ToList()
        };
    }

    [Authorize(AbpAdminPermissions.TenantPackages.Update)]
    [OperationLog("租户套餐", "调整菜单勾选", BizNo = "{{id}}", Success = "调整了租户套餐「{{tenantPackage(id)}}」的菜单勾选")]
    public virtual async Task UpdateMenuSelectionAsync(Guid id, UpdateTenantPackageMenusDto input)
    {
        EnsureHostSide();
        var package = await GetPackageAsync(id);

        var templateMenus = await GetHostTemplateMenusAsync();

        var templateIds = templateMenus.Select(x => x.Id).ToHashSet();
        var invalid = input.MenuIds.Where(x => !templateIds.Contains(x)).ToList();
        if (invalid.Count > 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.InvalidTemplateMenu)
                .WithData("Count", invalid.Count);
        }

        package.SetMenus(input.MenuIds, GuidGenerator);
        await _packageRepository.UpdateAsync(package, autoSave: true);
    }

    private async Task<List<Menu>> GetHostTemplateMenusAsync()
    {
        using (_dataFilter.Disable<IMultiTenant>())
        {
            return await _menuRepository.GetListAsync(x => x.TenantId == null);
        }
    }

    private async Task<TenantPackage> GetPackageAsync(Guid id)
    {
        var query = await _packageRepository.WithDetailsAsync(x => x.Menus);
        var package = await AsyncExecuter.FirstOrDefaultAsync(query.Where(x => x.Id == id));
        if (package == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNotFound)
                .WithData("Id", id);
        }

        return package;
    }

    private async Task EnsureNameUniqueAsync(string name, Guid? excludeId = null)
    {
        var existing = await _packageRepository.FindAsync(x => x.Name == name && x.Id != excludeId);
        if (existing != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.TenantPackages.TenantPackageNameDuplicate)
                .WithData("Name", name);
        }
    }

    private static TenantPackageDto ToDto(TenantPackage package) => new()
    {
        Id = package.Id,
        Name = package.Name,
        Remark = package.Remark,
        MenuCount = package.Menus.Count
    };
}
