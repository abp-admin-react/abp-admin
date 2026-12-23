using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Volo.Abp.Domain.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

/// <summary>
/// 角色成员和授权来源只统计操作者可见的员工。
/// </summary>
[Authorize(IdentityPermissions.Roles.Default)]
public class RoleUserAdminAppService : ApplicationService, IRoleUserAdminAppService
{
    private readonly IIdentityRoleRepository _roleRepository;

    public RoleUserAdminAppService(IIdentityRoleRepository roleRepository)
    {
        _roleRepository = roleRepository;
    }

    public virtual async Task<PagedResultDto<IdentityRoleDto>> QueryRolesAsync(GridQueryInput input)
    {
        var rows = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().RolesAsync();
        var grid = new GridQueryDefinition<RoleGridRecord>()
            .SearchableField("name", x => x.Role.Name)
            .SearchableField("extraProperties.Remark", x => x.Remark)
            .Field("isStatic", x => x.Role.IsStatic)
            .Field("isDefault", x => x.Role.IsDefault);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "name", false, x => x.Role.Id,
            x => ObjectMapper.Map<IdentityRole, IdentityRoleDto>(x.Role));
        return new(page.TotalCount, page.Items);
    }

    /// <summary>以员工为查询根，直授和多个部门同时命中也只占一行。仅加载当前页的来源。</summary>
    /// <param name="roleId">当前租户下的目标角色。</param>
    /// <param name="input">只对员工列表生效的查询条件，不改变角色覆盖人数。</param>
    /// <returns>直授人数、去重人数、涉及部门和当前页的授权来源。</returns>
    [Authorize(IdentityPermissions.Users.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
    [HttpPost("/api/app/role-user-admin/usage")]
    public virtual async Task<RoleUsageDto> QueryUsageAsync(Guid roleId, GridQueryInput input)
    {
        await _roleRepository.GetAsync(roleId);
        var units = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<OrganizationUnit, Guid>>()
            .GetQueryableAsync();
        var departments = await AsyncExecuter.ToListAsync(units.Where(unit => unit.Roles.Any(r => r.RoleId == roleId))
            .OrderBy(unit => unit.Code)
            .Select(unit => new RoleDepartmentDto { Id = unit.Id, DisplayName = unit.DisplayName }));
        var departmentIds = departments.Select(unit => unit.Id).ToArray();
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var direct = users.Where(x => x.User.Roles.Any(r => r.RoleId == roleId));
        var holders = departmentIds.Length == 0 ? direct : users.Where(x => x.User.Roles.Any(r => r.RoleId == roleId)
            || x.User.OrganizationUnits.Any(o => departmentIds.Contains(o.OrganizationUnitId)));
        var page = await new GridQueryDefinition<UserGridRecord>()
            .SearchableField("displayName", x => x.DisplayName)
            .SearchableField("id", x => x.User.Id)
            .ReadPageAsync(holders, input, AsyncExecuter, "displayName", false, x => x.User.Id,
                x => new RoleHolderDto { Id = x.User.Id, DisplayName = x.DisplayName });

        var ids = page.Items.Select(x => x.Id).ToArray();
        if (departmentIds.Length == 0)
        {
            foreach (var item in page.Items) item.IsDirect = true;
        }
        else if (ids.Length > 0)
        {
            var directIds = (await AsyncExecuter.ToListAsync(direct.Where(x => ids.Contains(x.User.Id))
                .Select(x => x.User.Id))).ToHashSet();
            var memberships = await AsyncExecuter.ToListAsync(users.Where(x => ids.Contains(x.User.Id))
                .SelectMany(x => x.User.OrganizationUnits.Where(o => departmentIds.Contains(o.OrganizationUnitId)),
                    (x, o) => new { x.User.Id, o.OrganizationUnitId }));
            var byUser = memberships.ToLookup(link => link.Id, link => link.OrganizationUnitId);
            foreach (var item in page.Items)
            {
                item.IsDirect = directIds.Contains(item.Id);
                item.DepartmentIds = byUser[item.Id].ToArray();
            }
        }

        var holderCount = string.IsNullOrWhiteSpace(input.Keyword) && input.Filters.Count == 0
            ? checked((int)page.TotalCount)
            : await AsyncExecuter.CountAsync(holders);
        return new RoleUsageDto
        {
            DirectCount = departmentIds.Length == 0 ? holderCount : await AsyncExecuter.CountAsync(direct),
            HolderCount = holderCount,
            Departments = departments.ToArray(),
            TotalCount = page.TotalCount,
            Items = page.Items
        };
    }

    [Authorize(IdentityPermissions.Users.Default)]
    [HttpPost("/api/app/role-user-admin/query")]
    public virtual async Task<PagedResultDto<RoleUserDto>> QueryAsync(Guid roleId, GridQueryInput input)
    {
        await _roleRepository.GetAsync(roleId);
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var query = users.Where(x => x.User.Roles.Any(link => link.RoleId == roleId));
        var fields = await EmployeeFields.ReadAsync(LazyServiceProvider.LazyGetRequiredService<IPermissionChecker>());
        var grid = new GridQueryDefinition<UserGridRecord>()
            .Field("id", x => x.User.Id)
            .SearchableField("nickname", x => x.DisplayName)
            .SearchableField("userName", x => fields.Contact && x.CanViewContact ? x.User.UserName : x.SafeLoginName)
            .SearchableField("name", x => x.User.Name)
            .Field("isActive", x => x.User.IsActive)
            .Field("creationTime", x => x.User.CreationTime);
        if (fields.Contact)
            grid.SearchableField("email", x => x.CanViewContact ? x.User.Email : null)
                .SearchableField("phoneNumber", x => x.CanViewContact ? x.User.PhoneNumber : null);
        if (fields.Security) grid.Field("lockoutEnd", x => x.CanViewSecurity ? x.User.LockoutEnd : null);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "nickname", false, x => x.User.Id,
            x => new RoleUserDto
            {
                Id = x.User.Id,
                UserName = fields.Contact && x.CanViewContact ? x.User.UserName : x.SafeLoginName ?? string.Empty,
                Nickname = x.Nickname,
                Name = x.User.Name,
                Email = fields.Contact && x.CanViewContact ? x.User.Email : StringMasker.Email(x.User.Email),
                PhoneNumber = fields.Contact && x.CanViewContact ? x.User.PhoneNumber : IdentityUserGridQuery.MaskPhone(x.User.PhoneNumber),
                IsActive = x.User.IsActive,
                LockoutEnd = fields.Security && x.CanViewSecurity ? x.User.LockoutEnd : null,
                CreationTime = x.User.CreationTime
            });
        return new(page.TotalCount, page.Items);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public virtual Task<PagedResultDto<RoleUserDto>> GetListAsync(Guid roleId, PagedAndSortedResultRequestDto input) =>
        QueryAsync(roleId, EmployeeListInput.From(input, "userName"));
}
