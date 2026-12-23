using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.Linq.DynamicQueryable;
using AbpAdmin.Permissions;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Identity;

/// <summary>在当前用户可见的员工范围内按动态条件搜索。</summary>
public interface IIdentityUserSearchAppService : IApplicationService
{
    Task<PagedResultDto<IdentityUserGridRowDto>> QueryAsync(GridQueryInput input);

    /// <summary>
    /// 可用字段元数据（字段名/类型/可用操作符），前端据此动态渲染筛选器。
    /// </summary>
    Task<List<DynamicSearchFieldDto>> GetAvailableFieldsAsync();

    /// <summary>按动态条件分页搜索用户。空条件组返回全部（分页内）。</summary>
    Task<PagedResultDto<IdentityUserSearchItemDto>> SearchAsync(IdentityUserDynamicSearchInput input);
}

/// <summary>员工列表和编辑表单共用的行。字段按行脱敏，操作权限仅用于展示，提交时仍由服务端复核。</summary>
public class IdentityUserGridRowDto : IdentityUserSearchItemDto
{
    public bool CanViewContact { get; set; }
    public bool CanViewSecurity { get; set; }
    public bool CanUpdate { get; set; }
    public bool CanExport { get; set; }
    public bool CanDelete { get; set; }
    public bool CanManageAccess { get; set; }
    public bool CanManageDepartments { get; set; }
    public bool CanManageRoles { get; set; }
    public bool CanManagePermissions { get; set; }
    public bool CanImpersonate { get; set; }
    public string? Nickname { get; set; }
    /// <summary>pending 表示历史账号尚未核实。账号已激活、未锁定与后台准入是独立条件。</summary>
    public string Admission { get; set; } = "pending";
    public Guid? EmployeeVersion { get; set; }
    public Guid? MemberId { get; set; }
    public bool IsBuiltIn { get; set; }
    public bool? PhoneNumberConfirmed { get; set; }
    public bool? LockoutEnabled { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    public bool? IsLocked { get; set; }
    public string Status => !IsActive ? "inactive" : IsLocked == true ? "locked" : "active";
    public bool? TwoFactorEnabled { get; set; }
    public int? AccessFailedCount { get; set; }
    public DateTimeOffset? LastPasswordChangeTime { get; set; }
    public string ConcurrencyStamp { get; set; } = default!;
}

/// <summary>动态搜索请求：条件组 + 分页 + 排序（白名单校验）。</summary>
public class IdentityUserDynamicSearchInput : PagedResultRequestDto
{
    /// <summary>最多允许 32 个搜索条件。</summary>
    [MaxLength(32)]
    public List<DynamicCondition> Conditions { get; set; } = new();

    /// <summary>排序字段须在可搜索字段的白名单内。</summary>
    public string? Sorting { get; set; }
}

/// <summary>可用字段元数据。</summary>
public class DynamicSearchFieldDto
{
    /// <summary>实体属性名（与 DynamicCondition.Field 完全一致，大小写敏感）。</summary>
    public string Field { get; set; } = default!;

    /// <summary>展示名（本地化键由前端按字段名映射）。</summary>
    public string DisplayName { get; set; } = default!;

    /// <summary>值的 JS 类型提示：string / number / boolean / date。</summary>
    public string ValueType { get; set; } = default!;

    /// <summary>该字段可用的操作符集合。</summary>
    public List<DynamicComparison> Comparisons { get; set; } = new();
}

/// <summary>搜索结果行（轻量视图，避免整个 IdentityUserDto 的字段面）。</summary>
public class IdentityUserSearchItemDto
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = default!;

    [Masked(MaskKindEnum.Email, PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact)]
    public string Email { get; set; } = default!;

    public string? Name { get; set; }

    public string? Surname { get; set; }

    [Masked(MaskKindEnum.Mobile, PlaintextPermission = AbpAdminPermissions.Identity.Users.ViewContact)]
    public string? PhoneNumber { get; set; }

    public bool IsActive { get; set; }

    public bool? EmailConfirmed { get; set; }

    public DateTime CreationTime { get; set; }
}
