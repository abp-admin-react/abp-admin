using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp;

namespace AbpAdmin.Identity;

[Authorize(AbpAdminPermissions.OrganizationUnits.Default)]
public class OrganizationUnitAppService : AbpAdminAppService, IOrganizationUnitAppService
{
    private readonly OrganizationUnitManager _organizationUnitManager;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityRoleRepository _roleRepository;

    public OrganizationUnitAppService(
        OrganizationUnitManager organizationUnitManager,
        IOrganizationUnitRepository organizationUnitRepository,
        IdentityUserManager userManager,
        IIdentityRoleRepository roleRepository)
    {
        _organizationUnitManager = organizationUnitManager;
        _organizationUnitRepository = organizationUnitRepository;
        _userManager = userManager;
        _roleRepository = roleRepository;
    }

    [HttpPost("/api/app/organization-unit/{id}/query-roles")]
    public virtual async Task<PagedResultDto<OrganizationUnitRoleDto>> QueryRolesAsync(Guid id, GridQueryInput input)
    {
        var unit = await _organizationUnitRepository.GetAsync(id, includeDetails: true);
        var roleIds = unit.Roles.Select(x => x.RoleId).ToList();
        var query = (await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<IdentityRole, Guid>>().GetQueryableAsync())
            .Where(x => roleIds.Contains(x.Id));
        var grid = new GridQueryDefinition<IdentityRole>()
            .SearchableField("name", x => x.Name);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "name", false, x => x.Id, x => new OrganizationUnitRoleDto { Id = x.Id, Name = x.Name });
        return new(page.TotalCount, page.Items);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    [HttpPost("/api/app/organization-unit/{id}/query-members")]
    public virtual async Task<PagedResultDto<OrganizationUnitUserDto>> QueryMembersAsync(Guid id, GridQueryInput input)
    {
        await _organizationUnitRepository.GetAsync(id);
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var query = users.Where(x => x.User.OrganizationUnits.Any(link => link.OrganizationUnitId == id));
        var viewContact = await AuthorizationService.IsGrantedAsync(AbpAdminPermissions.Identity.Users.ViewContact);
        var grid = new GridQueryDefinition<UserGridRecord>()
            .Field("id", x => x.User.Id)
            .SearchableField("nickname", x => x.DisplayName)
            .SearchableField("userName", x => viewContact && x.CanViewContact ? x.User.UserName : x.SafeLoginName);
        if (viewContact)
            grid.SearchableField("email", x => x.CanViewContact ? x.User.Email : null);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "nickname", false, x => x.User.Id, x =>
            new OrganizationUnitUserDto
            {
                Id = x.User.Id, Nickname = x.Nickname, CanManageDepartments = x.CanManageDepartments,
                Email = viewContact && x.CanViewContact ? x.User.Email : StringMasker.Email(x.User.Email),
                UserName = viewContact && x.CanViewContact ? x.User.UserName : x.SafeLoginName ?? string.Empty
            });
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<System.Collections.Generic.List<OrganizationUnitDto>> GetListAsync()
    {
        var units = await _organizationUnitRepository.GetListAsync(includeDetails: false);
        return units
            .OrderBy(x => x.Code)
            .Select(MapToDto)
            .ToList();
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.Create)]
    public virtual async Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitDto input)
    {
        var ou = new OrganizationUnit(
            GuidGenerator.Create(),
            input.DisplayName,
            input.ParentId,
            CurrentTenant.Id);
        await _organizationUnitManager.CreateAsync(ou);
        return MapToDto(ou);
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.Update)]
    public virtual async Task<OrganizationUnitDto> UpdateAsync(Guid id, UpdateOrganizationUnitDto input)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        ou.DisplayName = input.DisplayName;
        await _organizationUnitManager.UpdateAsync(ou);
        return MapToDto(ou);
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        await _organizationUnitManager.DeleteAsync(id);
    }

    /// <summary>移动组织单元。请求体中的 parentId 为空表示移到根级。</summary>
    [Authorize(AbpAdminPermissions.OrganizationUnits.Update)]
    public virtual async Task MoveAsync(Guid id, MoveOrganizationUnitInput input)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        if (input.ParentId.HasValue)
        {
            var targetParent = await _organizationUnitRepository.GetAsync(input.ParentId.Value);
            if (targetParent.Code.StartsWith(ou.Code))
            {
                throw new UserFriendlyException(L["OrganizationUnit:CannotMoveIntoOwnSubtree", ou.DisplayName]);
            }
        }

        await _organizationUnitManager.MoveAsync(id, input.ParentId);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public virtual Task<PagedResultDto<OrganizationUnitUserDto>> GetMembersAsync(
        Guid id, PagedAndSortedResultRequestDto input) =>
        QueryMembersAsync(id, EmployeeListInput.From(input, "userName"));

    [Authorize(IdentityPermissions.Users.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    public virtual async Task AddMembersAsync(Guid id, Guid[] userIds)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);

        if (CurrentUser.IsAuthenticated &&
            !OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(CurrentUser.Roles))
        {
            foreach (var role in await _organizationUnitRepository.GetRolesAsync(ou))
            {
                OrganizationUnitRoleConferralGuard.EnsureRoleAttachable(role.Name, CurrentUser.Roles);
            }
        }

        var ids = userIds.Distinct().ToArray();
        var visible = await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>()
            .QueryAsync(AbpAdminPermissions.OrganizationUnits.ManageMembers);
        var users = await AsyncExecuter.ToListAsync(visible.Where(u => ids.Contains(u.Id)));
        if (users.Count != ids.Length) throw new AbpAuthorizationException();
        foreach (var user in users)
            await _userManager.AddToOrganizationUnitAsync(user, ou);
    }

    [Authorize(IdentityPermissions.Users.Default)]
    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    public virtual async Task RemoveMemberAsync(Guid id, Guid userId)
    {
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>()
            .EnsureVisibleAsync(userId, AbpAdminPermissions.OrganizationUnits.ManageMembers);
        await _organizationUnitRepository.GetAsync(id);
        await _userManager.RemoveFromOrganizationUnitAsync(userId, id);
    }

    public virtual async Task<ListResultDto<OrganizationUnitRoleDto>> GetRolesAsync(Guid id)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        var roles = await _organizationUnitRepository.GetRolesAsync(ou);
        return new ListResultDto<OrganizationUnitRoleDto>(
            roles.Select(x => new OrganizationUnitRoleDto
            {
                Id = x.Id,
                Name = x.Name
            }).ToList());
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageRoles)]
    public virtual async Task AddRolesAsync(Guid id, Guid[] roleIds)
    {
        var distinctRoleIds = roleIds.Distinct().ToList();
        if (CurrentUser.IsAuthenticated &&
            !OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(CurrentUser.Roles))
        {
            var rolesById = (await _roleRepository.GetListAsync())
                .Where(r => distinctRoleIds.Contains(r.Id))
                .ToDictionary(r => r.Id);
            foreach (var roleId in distinctRoleIds)
            {
                if (!rolesById.TryGetValue(roleId, out var role))
                {
                    throw new EntityNotFoundException(typeof(IdentityRole), roleId);
                }

                OrganizationUnitRoleConferralGuard.EnsureRoleAttachable(role.Name, CurrentUser.Roles);
            }
        }

        foreach (var roleId in distinctRoleIds)
        {
            await _organizationUnitManager.AddRoleToOrganizationUnitAsync(roleId, id);
        }
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageRoles)]
    public virtual async Task RemoveRoleAsync(Guid id, Guid roleId)
    {
        await _organizationUnitManager.RemoveRoleFromOrganizationUnitAsync(roleId, id);
    }

    private static OrganizationUnitDto MapToDto(OrganizationUnit ou)
    {
        return new OrganizationUnitDto
        {
            Id = ou.Id,
            ParentId = ou.ParentId,
            Code = ou.Code,
            DisplayName = ou.DisplayName
        };
    }
}
