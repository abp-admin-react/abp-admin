using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.PermissionManagement;

namespace AbpAdmin.Identity;

public interface IRolePermissionAppService : IApplicationService
{
    Task<RolePermissionListResultDto> GetAsync(Guid id, string expectedRoleName);
    Task UpdateAsync(Guid id, UpdateRolePermissionsDto input);
}

public class RolePermissionListResultDto : GetPermissionListResultDto
{
    public List<RolePermissionMenuItemDto> MenuTree { get; set; } = [];
    public List<RolePermissionUsageDto> PermissionUsages { get; set; } = [];
}

public class RolePermissionUsageDto
{
    public string Name { get; set; } = string.Empty;
    public string Section { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IndividualOnly { get; set; }
}

public class RolePermissionMenuItemDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsCustomTitle { get; set; }
    public string? TemplateKey { get; set; }
    public string? Name { get; set; }
    public string? Path { get; set; }
    public string? Icon { get; set; }
    public string[] PermissionNames { get; set; } = [];
    public List<RolePermissionMenuItemDto> Children { get; set; } = [];
}

public class UpdateRolePermissionsDto
{
    [Required]
    public string ExpectedRoleName { get; set; } = string.Empty;

    [Required]
    public required UpdatePermissionDto[] Permissions { get; set; }
}
