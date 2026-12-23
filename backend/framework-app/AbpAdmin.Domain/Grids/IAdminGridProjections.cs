using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Identity;
using Volo.Abp.OpenIddict.Authorizations;
using Volo.Abp.OpenIddict.Tokens;
using Volo.Abp.TenantManagement;

namespace AbpAdmin.Grids;

public interface IAdminGridProjections
{
    Task<IQueryable<UserGridRecord>> UsersAsync();
    Task<Dictionary<Guid, string?>> UserDisplayNamesAsync(IEnumerable<Guid?> ids, CancellationToken cancellationToken = default);
    Task<IQueryable<SubjectGridRecord<OpenIddictToken>>> TokensAsync();
    Task<IQueryable<SubjectGridRecord<OpenIddictAuthorization>>> AuthorizationsAsync();
    Task<IQueryable<RoleGridRecord>> RolesAsync();
    Task<IQueryable<TenantGridRecord>> TenantsAsync(bool canReadEditionNames, bool canReadPackages);
}

public sealed class SubjectGridRecord<T>
{
    public T Row { get; init; } = default!;
    public string? ApplicationClientId { get; init; }
    public string? UserDisplayName { get; init; }
}

public sealed class UserGridRecord
{
    public IdentityUser User { get; init; } = default!;
    public string? Nickname { get; init; }
    public AbpAdmin.Identity.EmployeeAccess? Employee { get; init; }
    public string? SafeLoginName { get; init; }
    public bool CanViewContact { get; init; }
    public bool CanViewSecurity { get; init; }
    public bool CanUpdate { get; init; }
    public bool CanExport { get; init; }
    public bool CanDelete { get; init; }
    public bool CanManageAccess { get; init; }
    public bool CanManageDepartments { get; init; }
    public bool CanManageRoles { get; init; }
    public bool CanManagePermissions { get; init; }
    public bool CanImpersonate { get; init; }
    public string? DisplayName { get; init; }
}

public sealed class RoleGridRecord
{
    public IdentityRole Role { get; init; } = default!;
    public string? Remark { get; init; }
}

public sealed class TenantGridRecord
{
    public Tenant Tenant { get; init; } = default!;
    public string? Edition { get; init; }
    public string? Package { get; init; }
    public int ActivationState { get; init; }
    public DateTime? EditionEnd { get; init; }
}
