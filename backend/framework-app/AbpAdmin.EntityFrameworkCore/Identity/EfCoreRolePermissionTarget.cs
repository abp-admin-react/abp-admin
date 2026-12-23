using System;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.ExceptionHandling;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.Threading;

namespace AbpAdmin.Identity;

public sealed class EfCoreRolePermissionTarget(IDbContextProvider<AbpAdminDbContext> provider,
    IDbContextProvider<IPermissionManagementDbContext> grantProvider, ICurrentTenant currentTenant, ICancellationTokenProvider cancellation)
    : IRolePermissionTarget, ITransientDependency
{
    private sealed class RoleKey
    {
        public string Name { get; set; } = null!;
        public string NormalizedName { get; set; } = null!;
        public bool IsDefault { get; set; }
    }

    private sealed class MissingRole(Guid id) : EntityNotFoundException(typeof(IdentityRole), id), IHasErrorCode
    {
        public string Code => ClientErrorCodes.NotFound;
    }

    public async Task<LockedPermissionRole> LockAsync(Guid id, string expectedRoleName, bool forUpdate) =>
        await FindLockedAsync(id, expectedRoleName, forUpdate) ?? throw new MissingRole(id);

    public Task<LockedPermissionRole?> LockForDeletionAsync(Guid id) =>
        FindLockedAsync(id, expectedRoleName: null, forUpdate: true);

    private async Task<LockedPermissionRole?> FindLockedAsync(Guid id, string? expectedRoleName, bool forUpdate)
    {
        var db = await provider.GetDbContextAsync();
        var grants = await grantProvider.GetDbContextAsync();
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        if (transaction == null || !ReferenceEquals(transaction, grants.Database.CurrentTransaction?.GetDbTransaction()))
        {
            throw new InvalidOperationException("Role and permission storage must share the same active database transaction.");
        }

        var tenantId = currentTenant.Id;
        var locked = forUpdate
            ? db.Database.SqlQuery<RoleKey>($"""SELECT "Name", "NormalizedName", "IsDefault" FROM "AbpRoles" WHERE "Id" = {id} AND "TenantId" IS NOT DISTINCT FROM {tenantId} FOR UPDATE""")
            : db.Database.SqlQuery<RoleKey>($"""SELECT "Name", "NormalizedName", "IsDefault" FROM "AbpRoles" WHERE "Id" = {id} AND "TenantId" IS NOT DISTINCT FROM {tenantId} FOR SHARE""");
        var role = await locked.SingleOrDefaultAsync(cancellation.Token);
        if (role == null) return null;
        if (expectedRoleName != null && !string.Equals(role.Name, expectedRoleName, StringComparison.Ordinal))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RolePermissionTargetChanged);
        }

        if (await db.Roles.AnyAsync(other => other.TenantId == tenantId && other.Id != id &&
            other.NormalizedName == role.NormalizedName, cancellation.Token))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Identity.RolePermissionNameAmbiguous);
        }

        return new(role.Name, role.IsDefault);
    }
}

/// <summary>个人授权只锁定当前租户中仍然存在的用户，删除、换租户和其他管理员写入须排队。</summary>
public sealed class EfCoreDirectUserPermissionTarget(IDbContextProvider<AbpAdminDbContext> provider,
    IDbContextProvider<IPermissionManagementDbContext> grants, ICurrentTenant tenant, ICancellationTokenProvider cancellation)
    : IDirectUserPermissionTarget, ITransientDependency
{
    public async Task LockAsync(Guid id)
    {
        var db = await provider.GetDbContextAsync();
        var grantDb = await grants.GetDbContextAsync();
        var transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        if (transaction == null || !ReferenceEquals(transaction, grantDb.Database.CurrentTransaction?.GetDbTransaction()))
            throw new InvalidOperationException("User and permission storage must share an active transaction.");
        var tenantId = tenant.Id;
        var user = await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM "AbpUsers"
            WHERE "Id" = {id} AND "TenantId" IS NOT DISTINCT FROM {tenantId} AND NOT "IsDeleted"
            FOR UPDATE
            """).ToListAsync(cancellation.Token);
        if (user.Count != 1) throw new EntityNotFoundException(typeof(IdentityUser), id);
    }
}
