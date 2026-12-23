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
    Task UpdateDirectUserAsync(Guid id, UpdatePermissionsDto input);
}

public class RolePermissionListResultDto : GetPermissionListResultDto
{
    public bool IsDefault { get; set; }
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
    /// <summary>在该位置展示的权限，包括页面操作和共享权限。</summary>
    public string[] PermissionNames { get; set; } = [];
    /// <summary>本页唯一负责编辑的按钮，顺序与 PermissionNames 一致。其余引用只用于跳转。</summary>
    public string[] PrimaryPermissionNames { get; set; } = [];
    /// <summary>侧栏入口的配置条件，不代表用户实际可见的菜单或页面访问权。</summary>
    public RoleMenuVisibilityDto Visibility { get; set; } = new();
    public List<RolePermissionMenuItemDto> Children { get; set; } = [];
}

/// <summary>仅列出本次角色查询可展示的条件。单项和任选组均有配置时须同时满足。</summary>
public class RoleMenuVisibilityDto
{
    /// <summary>必须具备的单项权限。</summary>
    public string? RequiredPermissionName { get; set; }
    /// <summary>配置了组合条件时还要满足其中至少一项。</summary>
    public string[] AnyPermissionNames { get; set; } = [];
    /// <summary>另有未展示的条件、工作区规则或账号检查。</summary>
    public bool HasOtherConditions { get; set; }
}

public class UpdateRolePermissionsDto
{
    public bool? ExpectedIsDefault { get; set; }
    [Required]
    public string ExpectedRoleName { get; set; } = string.Empty;

    [Required]
    public required UpdatePermissionDto[] Permissions { get; set; }

    /// <summary>仅包含待修改项在保存前的状态。省略时保留旧客户端按项更新的语义。</summary>
    public UpdatePermissionDto[]? ExpectedPermissions { get; set; }
}
