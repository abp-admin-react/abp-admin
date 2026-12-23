using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using AbpAdmin.Permissions;

namespace AbpAdmin.Identity;

public interface IOrganizationUnitAppService : IApplicationService
{
    Task<PagedResultDto<OrganizationUnitRoleDto>> QueryRolesAsync(Guid id, GridQueryInput input);

    Task<PagedResultDto<OrganizationUnitUserDto>> QueryMembersAsync(Guid id, GridQueryInput input);

    Task<List<OrganizationUnitDto>> GetListAsync();

    Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitDto input);

    Task<OrganizationUnitDto> UpdateAsync(Guid id, UpdateOrganizationUnitDto input);

    Task DeleteAsync(Guid id);

    /// <summary>移动组织单元。请求体中的 ParentId 为空时移到根级。</summary>
    Task MoveAsync(Guid id, MoveOrganizationUnitInput input);

    Task<PagedResultDto<OrganizationUnitUserDto>> GetMembersAsync(Guid id, PagedAndSortedResultRequestDto input);

    Task AddMembersAsync(Guid id, Guid[] userIds);

    Task RemoveMemberAsync(Guid id, Guid userId);

    Task<ListResultDto<OrganizationUnitRoleDto>> GetRolesAsync(Guid id);

    Task AddRolesAsync(Guid id, Guid[] roleIds);

    Task RemoveRoleAsync(Guid id, Guid roleId);
}

public class OrganizationUnitDto : EntityDto<Guid>
{
    public Guid? ParentId { get; set; }

    public string Code { get; set; } = default!;

    public string DisplayName { get; set; } = default!;
}

public class CreateOrganizationUnitDto
{
    public Guid? ParentId { get; set; }

    [Required]
    [StringLength(128)]
    public string DisplayName { get; set; } = default!;
}

public class UpdateOrganizationUnitDto
{
    [Required]
    [StringLength(128)]
    public string DisplayName { get; set; } = default!;
}

/// <summary>目标父节点不能位于当前子树，留空表示移到根级。</summary>
public class MoveOrganizationUnitInput
{
    public Guid? ParentId { get; set; }
}

public class OrganizationUnitUserDto : EntityDto<Guid>
{
    public bool CanManageDepartments { get; set; }

    public string? Nickname { get; set; }

    public string UserName { get; set; } = default!;

    [Masked(MaskKindEnum.Email, PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact)]
    public string? Email { get; set; }
}

public class OrganizationUnitRoleDto : EntityDto<Guid>
{
    public string Name { get; set; } = default!;
}
