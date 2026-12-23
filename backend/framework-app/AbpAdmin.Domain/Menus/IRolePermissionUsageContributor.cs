using System.Collections.Generic;

namespace AbpAdmin.Menus;

public interface IRolePermissionUsageContributor
{
    IEnumerable<RolePermissionUsage> GetUsages() => [];
    IEnumerable<RolePermissionPageBinding> GetPageBindings() => [];
}

public sealed record RolePermissionUsage(string Name, string Section, string Description, bool IndividualOnly,
    params string[] PagePaths);

public sealed record RolePermissionPageBinding(string PermissionName, params string[] PagePaths);
