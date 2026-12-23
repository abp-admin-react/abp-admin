using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Tenants;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using IdentityRole = Volo.Abp.Identity.IdentityRole;

namespace AbpAdmin.Identity;

/// <summary>员工身份独立于角色、默认授权、部门和会员。只能从明确的员工创建或准入流程登记。</summary>
public class EmployeeRegistry(
    IRepository<EmployeeAccess, Guid> employees,
    IReadOnlyRepository<IdentityUser, Guid> users,
    IdentityUserManager userManager,
    IUnitOfWorkManager work,
    IDataFilter<IMultiTenant> tenantFilter) : DomainService
{
    public const string PlatformLogin = "superadmin";
    public const string VersionClaim = "abp_admin_employee_version";
    public const string SourceClaim = "abp_admin_employee_source";
    public const string SwitchedAccountClaim = "abp_admin_switched_account";
    internal const string BootstrapKey = "AbpAdmin.Identity.CreatingBuiltInEmployee";

    public async Task<bool> IsBuiltInAsync(Guid id) =>
        (await employees.FindAsync(e => e.Id == id && e.TenantId == CurrentTenant.Id))?.IsBuiltIn == true;

    public async Task<bool> CanLinkAccountAsync(Guid id) =>
        await employees.FindAsync(e => e.Id == id && e.TenantId == CurrentTenant.Id)
            is { IsEnabled: true, IsBuiltIn: false };

    /// <summary>删除员工时断开关联，不删除会员。离职只撤销准入，保留现有的本人关联。</summary>
    public async Task RemoveForDeletionAsync(Guid id)
    {
        var row = await employees.FindAsync(e => e.Id == id && e.TenantId == CurrentTenant.Id);
        if (row == null) return;
        if (row.IsBuiltIn) throw new BusinessException(ClientErrorCodes.Forbidden);
        await LazyServiceProvider.LazyGetRequiredService<IDirectUserPermissionTarget>().LockAsync(id);
        if (row.MemberId is { } memberId)
        {
            await LazyServiceProvider.LazyGetRequiredService<IMemberLock>().AcquireAsync(memberId);
            await LazyServiceProvider.LazyGetRequiredService<IRepository<MemberLinkChallenge, Guid>>()
                .DeleteAsync(c => c.Id == memberId && c.TenantId == CurrentTenant.Id);
        }
        row.ChangeAdmission(false);
        await employees.DeleteAsync(row, autoSave: true);
    }

    public async Task EnrollAsync(Guid id)
    {
        await employees.InsertAsync(new EmployeeAccess(id, CurrentTenant.Id), autoSave: true);
    }

    internal async Task RejectAmbiguousRoleAsync(Guid? roleId, string login)
    {
        var tenant = CurrentTenant.Id;
        if (await employees.AnyAsync(e => e.IsBuiltIn && e.TenantId == tenant) ||
            await userManager.FindByNameAsync(login) != null ||
            tenant == null && await userManager.FindByNameAsync("admin") != null ||
            roleId.HasValue && await users.AnyAsync(u => u.TenantId == tenant && u.Roles.Any(r => r.RoleId == roleId)))
            throw new InvalidOperationException("内置管理员角色缺失或属性异常，请核对原管理员及角色的静态、默认标记。");
    }

    internal async Task EnsureBuiltInAsync(IdentityRole role, string login, bool wasCreated)
    {
        var tenantId = CurrentTenant.Id;
        var existing = await employees.FindAsync(e => e.IsBuiltIn && e.TenantId == tenantId);
        var expected = tenantId.HasValue && existing != null
            ? await userManager.FindByIdAsync(existing.Id.ToString())
            : await userManager.FindByNameAsync(login);
        var legacy = tenantId.HasValue ? null : await userManager.FindByNameAsync("admin");
        if (legacy != null && expected != null)
            throw new InvalidOperationException("平台 admin 和 superadmin 同时存在，请先核对两个账号及原始管理员 ID。");

        var account = legacy ?? expected;
        var admins = (await users.GetQueryableAsync()).Where(u => u.TenantId == tenantId &&
            !u.IsDeleted && u.Roles.Any(r => r.RoleId == role.Id));
        if (account == null)
        {
            if (wasCreated || existing != null || await AsyncExecuter.AnyAsync(admins))
                throw new InvalidOperationException("未找到已登记的内置管理员，请核对管理员 ID。");
            return;
        }
        if (existing != null && existing.Id != account.Id ||
            account.TenantId != tenantId || !await AsyncExecuter.AnyAsync(admins.Where(u => u.Id == account.Id)) ||
            existing == null && await employees.AnyAsync(e => e.Id == account.Id))
            throw new InvalidOperationException("无法确定内置管理员的直接角色和账号归属，请核对原始 ID 后重试。");

        if (!tenantId.HasValue && account.UserName != PlatformLogin)
        {
            (await userManager.SetUserNameAsync(account, PlatformLogin)).CheckErrors();
            (await userManager.UpdateSecurityStampAsync(account)).CheckErrors();
        }
        if (existing == null)
            await employees.InsertAsync(new EmployeeAccess(account.Id, tenantId, builtIn: true), autoSave: true);
    }

    private async Task<bool> IsTenantAvailableAsync(Guid? tenantId)
    {
        if (!tenantId.HasValue) return true;
        try
        {
            await LazyServiceProvider.LazyGetRequiredService<TenantActivationChecker>().CheckAsync(tenantId.Value);
            return true;
        }
        catch (BusinessException ex) when (ex.Code is AbpAdminDomainErrorCodes.Tenants.TenantIsPassive or
                                               AbpAdminDomainErrorCodes.Tenants.TenantActivationExpired)
        {
            return false;
        }
    }

    /// <summary>从已经验证的票据或登录账号取得租户。认证中间件可能早于请求租户解析执行。</summary>
    public async Task<Guid?> CurrentVersionAsync(Guid userId, Guid? tenantId)
    {
        if (!await IsTenantAvailableAsync(tenantId)) return null;
        using var tenant = CurrentTenant.Change(tenantId);
        using var filter = tenantFilter.Enable();
        using var unit = work.Begin(requiresNew: true, isTransactional: false);
        var active = await ActiveAsync(tenantId);
        var result = await AsyncExecuter.SingleOrDefaultAsync(
            active.Where(e => e.Id == userId).Select(e => (Guid?)e.SessionVersion));
        await unit.CompleteAsync();
        return result;
    }

    public async Task<IQueryable<EmployeeAccess>> ActiveAsync(Guid? tenantId)
    {
        var now = DateTimeOffset.UtcNow;
        return from e in await employees.GetQueryableAsync()
               join u in await users.GetQueryableAsync() on e.Id equals u.Id
               where e.TenantId == tenantId && u.TenantId == tenantId && e.IsEnabled && u.IsActive && !u.IsDeleted &&
                     (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now)
               select e;
    }

    public async Task<HashSet<EmployeeTicketKey>> FindActiveTicketsAsync(
        Guid? tenantId, IReadOnlyCollection<EmployeeTicketKey> tickets, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!await IsTenantAvailableAsync(tenantId)) return [];
        using var tenant = CurrentTenant.Change(tenantId);
        using var filter = tenantFilter.Enable();
        using var unit = work.Begin(requiresNew: true, isTransactional: false);
        var ids = tickets.Select(t => t.UserId).Distinct().ToArray();
        var rows = await AsyncExecuter.ToListAsync((await ActiveAsync(tenantId)).Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, e.SessionVersion }), cancellationToken);
        var versions = rows.ToDictionary(e => e.Id, e => e.SessionVersion);
        var sessionIds = tickets.Select(t => t.SessionId).OfType<string>().Distinct().ToArray();
        var sessions = new HashSet<(Guid UserId, string SessionId)>();
        if (sessionIds.Length != 0)
        {
            var query = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<IdentitySession, Guid>>()
                .GetQueryableAsync();
            var valid = await AsyncExecuter.ToListAsync(query.Where(s => s.TenantId == tenantId && sessionIds.Contains(s.SessionId))
                .Select(s => new { s.UserId, s.SessionId }), cancellationToken);
            foreach (var row in valid) sessions.Add((row.UserId, row.SessionId));
        }
        await unit.CompleteAsync(cancellationToken);
        return tickets.Where(t => versions.TryGetValue(t.UserId, out var version) && version == t.Version &&
            (t.SessionId == null || sessions.Contains((t.UserId, t.SessionId)))).ToHashSet();
    }
}

public readonly record struct EmployeeTicketKey(Guid UserId, Guid Version, string? SessionId);
