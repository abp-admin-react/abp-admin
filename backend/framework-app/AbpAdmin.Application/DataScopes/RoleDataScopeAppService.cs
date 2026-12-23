using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Identity;
using AbpAdmin.Localization;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Volo.Abp.Validation;

namespace AbpAdmin.DataScopes;

[Authorize(AbpAdminPermissions.DataScopes.Manage)]
public class RoleDataScopeAppService : ApplicationService, IRoleDataScopeAppService
{
    private static readonly string[] SortableFields =
    [
        nameof(RoleDataScope.RoleName),
        nameof(RoleDataScope.ScopeType),
        nameof(RoleDataScope.CreationTime)
    ];

    private readonly IRepository<RoleDataScope, Guid> _repository;
    private readonly IIdentityRoleRepository _roleRepository;
    private readonly IRepository<OrganizationUnit, Guid> _ouQueryRepository;
    private readonly ICurrentDataScopeProvider _currentDataScopeProvider;

    public RoleDataScopeAppService(
        IRepository<RoleDataScope, Guid> repository,
        IIdentityRoleRepository roleRepository,
        IRepository<OrganizationUnit, Guid> ouQueryRepository,
        ICurrentDataScopeProvider currentDataScopeProvider)
    {
        _repository = repository;
        _roleRepository = roleRepository;
        _ouQueryRepository = ouQueryRepository;
        _currentDataScopeProvider = currentDataScopeProvider;
        LocalizationResource = typeof(AbpAdminResource);
    }

    public async Task<PagedResultDto<RoleDataScopeDto>> GetListAsync(PagedAndSortedResultRequestDto input)
    {
        if (!SortingWhitelist.IsValid(input.Sorting, SortableFields))
        {
            throw new AbpValidationException(L["AbpAdmin:InvalidSortingFormat", input.Sorting ?? string.Empty]);
        }

        var queryable = (await QueryAsync()).Where(x => x.Purpose == DataScopePurposeEnum.Business);

        var totalCount = await AsyncExecuter.CountAsync(queryable);

        var items = await AsyncExecuter.ToListAsync(
            queryable
                .OrderBy(input.Sorting ?? nameof(RoleDataScope.RoleName))
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
        );

        return new PagedResultDto<RoleDataScopeDto>(
            totalCount,
            items.Select(MapToDto).ToList()
        );
    }

    public async Task<RoleDataScopeDto> GetAsync(Guid id)
    {
        return MapToDto(await GetScopeAsync(id));
    }

    public async Task<RoleDataScopeDto> GetByRoleNameAsync(string roleName, DataScopePurposeEnum purpose = DataScopePurposeEnum.Business)
    {
        if (!Enum.IsDefined(purpose)) throw new AbpValidationException("无效的数据范围用途。");
        var queryable = await QueryAsync();
        var entity = await AsyncExecuter.FirstOrDefaultAsync(queryable.Where(x => x.RoleName == roleName && x.Purpose == purpose));
        if (entity == null)
        {
            throw new BusinessException(ClientErrorCodes.NotFound);
        }
        return MapToDto(entity);
    }

    [OperationLog("数据范围管理", "配置数据范围", BizNo = "{{input.roleName}}",
        Success = "为角色 {{input.roleName}} 配置了 {{input.purpose}} 范围：{{input.scopeType}}")]
    [UnitOfWork(isTransactional: true)]
    public async Task<RoleDataScopeDto> CreateAsync(CreateUpdateRoleDataScopeDto input)
    {
        var canonicalRoleName = await GetCanonicalRoleNameAsync(input.RoleName);

        if (await _repository.AnyAsync(x => x.TenantId == CurrentTenant.Id &&
            x.RoleName == canonicalRoleName && x.Purpose == input.Purpose))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeAlreadyExists)
                .WithData("RoleName", canonicalRoleName);
        }

        foreach (var limit in await GetGrantLimitsAsync(canonicalRoleName, input.Purpose))
            limit.EnsureCanGrant(input.ScopeType, input.CustomOrganizationUnitIds);

        var entity = new RoleDataScope(
            GuidGenerator.Create(),
            canonicalRoleName,
            input.ScopeType,
            CurrentTenant.Id,
            input.Purpose
        );

        await ValidateOrganizationUnitsAsync(input);
        ApplyCustomOrganizationUnits(entity, input);

        await _repository.InsertAsync(entity);
        return MapToDto(entity);
    }

    [OperationLog("数据范围管理", "调整数据范围", BizNo = "{{input.roleName}}",
        Success = "调整了角色 {{input.roleName}} 的 {{input.purpose}} 范围为：{{input.scopeType}}")]
    [UnitOfWork(isTransactional: true)]
    public async Task<RoleDataScopeDto> UpdateAsync(Guid id, CreateUpdateRoleDataScopeDto input)
    {
        var canonicalRoleName = await GetCanonicalRoleNameAsync(input.RoleName);
        var entity = await GetScopeAsync(id);
        if (input.Purpose != entity.Purpose)
            throw new AbpValidationException("不能更改数据范围的用途。");
        if (canonicalRoleName != entity.RoleName)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeAlreadyExists)
                .WithData("RoleName", canonicalRoleName);
        }

        foreach (var limit in await GetGrantLimitsAsync(entity.RoleName, entity.Purpose))
        {
            limit.EnsureCanGrant(entity.ScopeType, entity.CustomOrganizationUnits.Select(ou => ou.OrganizationUnitId));
            limit.EnsureCanGrant(input.ScopeType, input.CustomOrganizationUnitIds);
        }
        await ValidateOrganizationUnitsAsync(input);
        entity.SetScopeType(input.ScopeType);
        ApplyCustomOrganizationUnits(entity, input);

        await _repository.UpdateAsync(entity);
        return MapToDto(entity);
    }

    [OperationLog("数据范围管理", "删除数据范围", BizNo = "{{id}}",
        Success = "删除了角色的数据范围配置（记录 {id}）")]
    [UnitOfWork(isTransactional: true)]
    public async Task DeleteAsync(Guid id)
    {
        var query = await _repository.GetQueryableAsync();
        var roleName = await AsyncExecuter.FirstOrDefaultAsync(query
            .Where(x => x.Id == id && x.TenantId == CurrentTenant.Id).Select(x => x.RoleName));
        if (roleName == null) return;

        await GetCanonicalRoleNameAsync(roleName);
        var entity = await GetScopeAsync(id);
        foreach (var limit in await GetGrantLimitsAsync(entity.RoleName, entity.Purpose))
            limit.EnsureCanGrant(entity.ScopeType, entity.CustomOrganizationUnits.Select(ou => ou.OrganizationUnitId));
        await _repository.DeleteAsync(entity);
    }

    private async Task<IQueryable<RoleDataScope>> QueryAsync()
    {
        var query = await _repository.WithDetailsAsync(x => x.CustomOrganizationUnits);
        return query.Where(x => x.TenantId == CurrentTenant.Id);
    }

    private async Task<RoleDataScope> GetScopeAsync(Guid id) =>
        await AsyncExecuter.FirstOrDefaultAsync((await QueryAsync()).Where(x => x.Id == id))
        ?? throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeNotFound).WithData("Id", id);

    private async Task<IReadOnlyList<DataScopeSnapshot>> GetGrantLimitsAsync(string roleName, DataScopePurposeEnum purpose) =>
        purpose switch
        {
            DataScopePurposeEnum.Business => [await _currentDataScopeProvider.GetAsync()],
            DataScopePurposeEnum.Employees => await _currentDataScopeProvider.GetEmployeeGrantLimitsAsync(roleName),
            _ => throw new AbpValidationException("无效的数据范围用途。")
        };

    private async Task<string> GetCanonicalRoleNameAsync(string roleName)
    {
        var role = await _roleRepository.FindByNormalizedNameAsync(roleName.ToUpperInvariant());
        if (role == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeRoleNotFound)
                .WithData("RoleName", roleName);
        }

        var target = LazyServiceProvider.LazyGetRequiredService<IRolePermissionTarget>();
        var locked = await target.LockAsync(role.Id, role.Name, forUpdate: true);
        OrganizationUnitRoleConferralGuard.EnsureNotAdminRole(locked.Name);
        return locked.Name;
    }

    private async Task ValidateOrganizationUnitsAsync(CreateUpdateRoleDataScopeDto input)
    {
        if (input.ScopeType != DataScopeTypeEnum.Custom) return;
        if (input.CustomOrganizationUnitIds.Count == 0)
            throw new AbpValidationException("请选择至少一个部门。");

        var distinctIds = input.CustomOrganizationUnitIds.Distinct().ToList();
        var existingCount = await _ouQueryRepository.CountAsync(x => x.TenantId == CurrentTenant.Id && distinctIds.Contains(x.Id));
        if (existingCount != distinctIds.Count)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.DataScopes.RoleDataScopeOrganizationUnitNotFound)
                .WithData("Count", distinctIds.Count - existingCount);
        }
    }

    private static void ApplyCustomOrganizationUnits(RoleDataScope entity, CreateUpdateRoleDataScopeDto input)
    {
        HashSet<Guid> added = input.ScopeType == DataScopeTypeEnum.Custom ? input.CustomOrganizationUnitIds.ToHashSet() : [];
        foreach (var unit in entity.CustomOrganizationUnits.ToArray())
            if (!added.Remove(unit.OrganizationUnitId))
                entity.CustomOrganizationUnits.Remove(unit);

        foreach (var ouId in added)
        {
            entity.CustomOrganizationUnits.Add(new RoleDataScopeOrganizationUnit(entity.Id, ouId));
        }
    }

    private RoleDataScopeDto MapToDto(RoleDataScope entity)
    {
        return ObjectMapper.Map<RoleDataScope, RoleDataScopeDto>(entity);
    }
}
