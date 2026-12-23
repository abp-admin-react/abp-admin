using System;
using AbpAdmin.Desensitization;
using Volo.Abp.Application.Dtos;
using AbpAdmin.Permissions;

namespace AbpAdmin.Identity;

/// <summary>
/// 角色下的用户（只读）。刻意只带身份识别与状态字段——不含角色列表/OU 等聚合信息，
/// 复杂维护去用户管理页完成。
/// </summary>
public class RoleUserDto : EntityDto<Guid>
{
    public string? Nickname { get; set; }

    public string UserName { get; set; } = default!;

    public string? Name { get; set; }

    [Masked(MaskKindEnum.Email, PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact)]
    public string? Email { get; set; }

    [Masked(MaskKindEnum.Mobile, PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact)]
    public string? PhoneNumber { get; set; }

    /// <summary>账号启用状态。禁用用户的角色仍在，但无法登录。</summary>
    public bool IsActive { get; set; }

    /// <summary>锁定截止时间。没有安全信息查看权限时也返回 null。</summary>
    public DateTimeOffset? LockoutEnd { get; set; }

    public DateTime CreationTime { get; set; }
}

/// <summary>计数不受表内筛选影响。TotalCount 是当前筛选的持有人数。</summary>
public sealed class RoleUsageDto : PagedResultDto<RoleHolderDto>
{
    public int DirectCount { get; init; }
    public int HolderCount { get; init; }
    public RoleDepartmentDto[] Departments { get; init; } = [];
}

public sealed class RoleDepartmentDto : EntityDto<Guid>
{
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class RoleHolderDto : EntityDto<Guid>
{
    public string? DisplayName { get; init; }
    public bool IsDirect { get; set; }
    public Guid[] DepartmentIds { get; set; } = [];
}
