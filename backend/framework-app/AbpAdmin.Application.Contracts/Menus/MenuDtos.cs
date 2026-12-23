using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Menus;

public interface IMenuAppService : IApplicationService
{
    /// <summary>管理端全量树（含停用/隐藏节点），供菜单管理页展示。</summary>
    Task<ListResultDto<MenuTreeDto>> GetTreeAsync();

    Task<MenuDto> GetAsync(Guid id);

    Task<MenuDto> CreateAsync(MenuCreateDto input);

    Task<MenuDto> UpdateAsync(Guid id, MenuUpdateDto input);

    /// <summary>配置角色授权树中本菜单下的按钮及顺序，不写入用户或角色授权。</summary>
    Task UpdateButtonsAsync(Guid id, MenuButtonsUpdateDto input);

    Task DeleteAsync(Guid id);

    /// <summary>可绑定的 ABP 权限树（平铺 name/displayName/parentName，前端组树）。</summary>
    Task<ListResultDto<PermissionOptionDto>> GetPermissionOptionsAsync();
}

public interface IMyMenuAppService : IApplicationService
{
    /// <summary>当前登录用户可见的菜单树（ABP 权限过滤 + 空目录折叠）。</summary>
    Task<ListResultDto<MyMenuItemDto>> GetAsync();
}

public class MenuDto : EntityDto<Guid>
{
    public Guid? TenantId { get; set; }

    public Guid? ParentId { get; set; }

    public MenuTypeEnum Type { get; set; }

    /// <summary>默认显示名。</summary>
    public string Title { get; set; } = default!;

    /// <summary>国际化 key 尾段，可空。</summary>
    public string? Name { get; set; }

    public string? Path { get; set; }

    public string? Icon { get; set; }

    public int OrderNo { get; set; }

    public bool IsHide { get; set; }

    public bool IsEnabled { get; set; }

    public string? PermissionName { get; set; }

    /// <summary>系统模板要求至少具备其中一项权限。</summary>
    public string[] AnyPermissionNames { get; set; } = [];

    public string? Remark { get; set; }

    /// <summary>编辑时回传加载时的并发戳。版本已变化时返回 409。</summary>
    public string? ConcurrencyStamp { get; set; }
}

public class MenuTreeDto : MenuDto
{
    /// <summary>管理端本页可选的全部操作。目录及套餐树不提供此字段。</summary>
    public string[]? AvailableButtonNames { get; set; }

    /// <summary>按配置顺序列在本页下的权限。独立于侧栏显示条件和实际授权。</summary>
    public string[] PagePermissionNames { get; set; } = [];

    public List<MenuTreeDto> Children { get; set; } = new();
}

public class MenuButtonsUpdateDto
{
    /// <summary>null 恢复模块默认值，空数组移出全部按钮。须显式发送该字段。</summary>
    [System.Text.Json.Serialization.JsonRequired]
    public string[]? PermissionNames { get; set; }

    [Required]
    public string ConcurrencyStamp { get; set; } = default!;
}

public class MenuCreateDto
{
    public Guid? ParentId { get; set; }

    public MenuTypeEnum Type { get; set; }

    [Required]
    [StringLength(MenuConsts.MaxTitleLength)]
    public string Title { get; set; } = default!;

    [StringLength(MenuConsts.MaxNameLength)]
    public string? Name { get; set; }

    [StringLength(MenuConsts.MaxPathLength)]
    public string? Path { get; set; }

    [StringLength(MenuConsts.MaxIconLength)]
    public string? Icon { get; set; }

    /// <summary>排序值（前端限制 0-9999）。</summary>
    [Range(0, 9999)]
    public int OrderNo { get; set; } = MenuConsts.DefaultOrderNo;

    public bool IsHide { get; set; }

    public bool IsEnabled { get; set; } = true;

    [StringLength(MenuConsts.MaxPermissionNameLength)]
    public string? PermissionName { get; set; }

    [StringLength(MenuConsts.MaxRemarkLength)]
    public string? Remark { get; set; }
}

public class MenuUpdateDto : MenuCreateDto
{
    /// <summary>并发戳。传入的版本过期时返回 409，旧客户端可省略。</summary>
    public string? ConcurrencyStamp { get; set; }
}

public class PermissionOptionDto
{
    public string Name { get; set; } = default!;

    public string DisplayName { get; set; } = default!;

    public string? ParentName { get; set; }
}

/// <summary>当前用户的导航项，包含默认标题、本地化键和图标。</summary>
public class MyMenuItemDto
{
    public string Title { get; set; } = default!;

    public bool IsCustomTitle { get; set; }

    public string? TemplateKey { get; set; }

    public string? Name { get; set; }

    public string? Path { get; set; }

    public string? Icon { get; set; }

    public List<MyMenuItemDto> Children { get; set; } = new();
}
