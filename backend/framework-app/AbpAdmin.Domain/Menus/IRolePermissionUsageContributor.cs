using System.Collections.Generic;

namespace AbpAdmin.Menus;

/// <summary>展示说明随权限所属模块发布；其他页面模块可追加同一权限的使用位置。</summary>
public interface IRolePermissionUsageContributor
{
    IEnumerable<RolePermissionUsage> GetUsages() => [];
    IEnumerable<RolePermissionPageBinding> GetPageBindings() => [];
}

/// <param name="Section">没有可见页面时使用的本地化业务分组。</param>
/// <param name="IndividualOnly">批量授予和批量撤销都跳过该权限；仍由 ABP 决定能否单项修改。</param>
public sealed record RolePermissionUsage(string Name, string Section, string Description, bool IndividualOnly,
    params string[] PagePaths);

public sealed record RolePermissionPageBinding(string PermissionName, params string[] PagePaths);
