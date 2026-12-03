using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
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
    private readonly IRepository<IdentityUser, Guid> _userQueryRepository;
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityRoleRepository _roleRepository;

    public OrganizationUnitAppService(
        OrganizationUnitManager organizationUnitManager,
        IOrganizationUnitRepository organizationUnitRepository,
        IRepository<IdentityUser, Guid> userQueryRepository,
        IdentityUserManager userManager,
        IIdentityRoleRepository roleRepository)
    {
        _organizationUnitManager = organizationUnitManager;
        _organizationUnitRepository = organizationUnitRepository;
        _userQueryRepository = userQueryRepository;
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

    [HttpPost("/api/app/organization-unit/{id}/query-members")]
    public virtual async Task<PagedResultDto<OrganizationUnitUserDto>> QueryMembersAsync(Guid id, GridQueryInput input)
    {
        await _organizationUnitRepository.GetAsync(id);
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var query = users.Where(x => x.User.OrganizationUnits.Any(link => link.OrganizationUnitId == id));
        var canReadEmail = await AuthorizationService.IsGrantedAsync(IdentityPermissions.Users.Update);
        var grid = new GridQueryDefinition<UserGridRecord>()
            .SearchableField("nickname", x => x.DisplayName)
            .SearchableField("userName", x => canReadEmail ? x.User.UserName : x.SafeLoginName);
        if (canReadEmail)
            grid.SearchableField("email", x => x.User.Email);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "nickname", false, x => x.User.Id, x =>
            new OrganizationUnitUserDto
            {
                Id = x.User.Id, Nickname = x.Nickname, Email = x.User.Email,
                UserName = canReadEmail ? x.User.UserName : x.SafeLoginName ?? string.Empty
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

    /// <summary>
    /// 移动组织单元。父子关系走请求体（MoveOrganizationUnitInput）而非路由段：
    /// 「移到根级」的 parentId=null 在路由段里无法表达，DTO 语义天然完整。
    /// </summary>
    [Authorize(AbpAdminPermissions.OrganizationUnits.Update)]
    public virtual async Task MoveAsync(Guid id, MoveOrganizationUnitInput input)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        if (input.ParentId.HasValue)
        {
            // 防环守卫（UI 不是控制，必须在服务端做）：ABP OrganizationUnitManager.MoveAsync
            // 只重算 Code、不校验后代，移入自身子树会让 Code 以自身旧前缀重算，
            // 层级树渲染、Code 前缀查询、OU 派生角色与数据范围全部失真且难以回滚。
            // OU Code 是祖先链物化路径：目标父的 Code 以本节点 Code 为前缀 ⇒ 目标在本节点子树内。
            // 已知限制（有意接受）：守卫读 Code 与 Manager 重算 Code 之间存在 TOCTOU 窗口
            // （需两个管理员并发反向移动同一对节点才可触达），未加事务隔离。
            var targetParent = await _organizationUnitRepository.GetAsync(input.ParentId.Value);
            if (targetParent.Code.StartsWith(ou.Code))
            {
                throw new UserFriendlyException(L["OrganizationUnit:CannotMoveIntoOwnSubtree", ou.DisplayName]);
            }
        }

        await _organizationUnitManager.MoveAsync(id, input.ParentId);
    }

    public virtual async Task<PagedResultDto<OrganizationUnitUserDto>> GetMembersAsync(
        Guid id,
        PagedAndSortedResultRequestDto input)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        var count = await _organizationUnitRepository.GetMembersCountAsync(ou);
        var users = await _organizationUnitRepository.GetMembersAsync(
            ou,
            input.Sorting,
            input.MaxResultCount,
            input.SkipCount);
        var canReadEmail = await AuthorizationService.IsGrantedAsync(IdentityPermissions.Users.Update);
        return new PagedResultDto<OrganizationUnitUserDto>(
            count,
            users.Select(x => new OrganizationUnitUserDto
            {
                Id = x.Id,
                UserName = canReadEmail ? x.UserName : UserNickname.SafeLoginName(x.UserName) ?? string.Empty,
                Nickname = x.GetProperty<string?>(UserNickname.PropertyName),
                Email = x.Email
            }).ToList());
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    public virtual async Task AddMembersAsync(Guid id, Guid[] userIds)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);

        // 反提权守卫（run-2 C-2，与 OrganizationUnitRoleConferralGuard 同口径）：OU 派生角色
        // 即完整角色成员资格——把成员加进一个挂着超越操作者自身权限角色的 OU，等价于
        // 向该成员授予那个角色。仅 admin 可授予任意角色，其他操作者只能授予己有角色。
        // 未认证的内部调用沿用原豁免；HTTP 入口仍受类级与方法级授权保护。
        if (CurrentUser.IsAuthenticated &&
            !OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(CurrentUser.Roles))
        {
            foreach (var role in await _organizationUnitRepository.GetRolesAsync(ou))
            {
                OrganizationUnitRoleConferralGuard.EnsureRoleAttachable(role.Name, CurrentUser.Roles);
            }
        }

        // 先批量取回用户（一次查询），再逐个加入（Manager 内含查重），替代逐用户 GetByIdAsync 的 N+1
        var distinctUserIds = userIds.Distinct().ToList();
        var users = await _userQueryRepository.GetListAsync(u => distinctUserIds.Contains(u.Id));

        var usersById = users.ToDictionary(u => u.Id);
        foreach (var userId in distinctUserIds)
        {
            if (!usersById.TryGetValue(userId, out var user))
            {
                // 与 GetByIdAsync（找不到抛 EntityNotFound）同一行为
                throw new EntityNotFoundException(typeof(IdentityUser), userId);
            }

            await _userManager.AddToOrganizationUnitAsync(user, ou);
        }
    }

    [Authorize(AbpAdminPermissions.OrganizationUnits.ManageMembers)]
    public virtual async Task RemoveMemberAsync(Guid id, Guid userId)
    {
        var ou = await _organizationUnitRepository.GetAsync(id);
        var user = await _userManager.GetByIdAsync(userId);
        await _userManager.RemoveFromOrganizationUnitAsync(user, ou);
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
        // OU 挂角色等价于给全体成员授该角色。遵守 ABP 的角色分配边界：
        // 仅 admin 豁免，其他操作者只能挂自己已持有的角色。
        // 未认证上下文跳过（后台作业/种子/单测直连）。
        var distinctRoleIds = roleIds.Distinct().ToList();
        if (CurrentUser.IsAuthenticated &&
            !OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(CurrentUser.Roles))
        {
            // IIdentityRoleRepository 无谓词 GetList；角色表规模小，一次全量再按 id 过滤。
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

    /// <summary>组织单元 → DTO 的唯一映射出口（收拢重复 3 份的手工映射）。</summary>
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
