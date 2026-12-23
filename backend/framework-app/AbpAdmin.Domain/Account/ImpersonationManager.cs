using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.Localization;
using Microsoft.Extensions.Localization;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Roles;
using Volo.Abp.Security.Claims;
using Volo.Abp.TenantManagement;
using Volo.Abp.Timing;
using Volo.Abp.Users;
using Volo.Abp.Uow;

namespace AbpAdmin.Account;

public class ImpersonationManager : DomainService
{
    private readonly IdentityUserManager _userManager;
    private readonly IReadOnlyRepository<EmployeeAccess, Guid> _employees;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IRepository<IdentityRole, Guid> _roleRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentUser _currentUser;
    private readonly IStringLocalizer<AbpAdminResource> _localizer;

    public ImpersonationManager(
        IdentityUserManager userManager,
        IReadOnlyRepository<EmployeeAccess, Guid> employees,
        IRepository<IdentityUser, Guid> userRepository,
        IRepository<IdentityRole, Guid> roleRepository,
        ITenantRepository tenantRepository,
        IDataFilter dataFilter,
        ICurrentUser currentUser,
        IStringLocalizer<AbpAdminResource> localizer)
    {
        _userManager = userManager;
        _employees = employees;
        _userRepository = userRepository;
        _roleRepository = roleRepository;
        _tenantRepository = tenantRepository;
        _dataFilter = dataFilter;
        _currentUser = currentUser;
        _localizer = localizer;
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task<ImpersonationTarget> CreateUserImpersonationAsync(Guid targetUserId)
    {
        var visible = await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().QueryAsync(EmployeeDirectoryPermissions.Impersonate);
        var targetUser = await AsyncExecuter.FirstOrDefaultAsync(visible.Where(user => user.Id == targetUserId));
        if (targetUser == null || targetUser.TenantId != _currentUser.TenantId || !IsAccountUsable(targetUser) ||
            await _employees.AnyAsync(e => e.Id == targetUserId && e.IsBuiltIn))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
        }

        return new ImpersonationTarget(targetUser, BuildImpersonatorClaims(_currentUser.Id, _currentUser.TenantId));
    }

    public virtual async Task<ImpersonationTarget> CreateTenantImpersonationAsync(Guid targetTenantId)
    {
        var tenant = await _tenantRepository.FindAsync(targetTenantId);
        if (tenant == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTenantNotFound);
        }

        using (_dataFilter.Disable<IMultiTenant>())
        {
            var roleQueryable = await _roleRepository.GetQueryableAsync();
            var adminRoleNormalizedName = AbpRoleConsts.AdminRoleName.ToUpperInvariant();
            var adminRole = await AsyncExecuter.FirstOrDefaultAsync(
                roleQueryable.Where(r => r.TenantId == targetTenantId && r.IsStatic && !r.IsDefault &&
                    r.NormalizedName == adminRoleNormalizedName));
            if (adminRole == null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTenantAdminNotFound);
            }

            var builtIn = (await _employees.GetQueryableAsync()).Where(e =>
                e.TenantId == targetTenantId && e.IsBuiltIn && e.IsEnabled);
            var userQueryable = await _userRepository.GetQueryableAsync();
            var targetUser = await AsyncExecuter.SingleOrDefaultAsync(
                userQueryable.Where(u => u.TenantId == targetTenantId && u.IsActive &&
                    builtIn.Any(e => e.Id == u.Id) && u.Roles.Any(ur => ur.RoleId == adminRole.Id)));
            if (targetUser == null || !IsAccountUsable(targetUser))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTenantAdminNotFound);
            }

            return new ImpersonationTarget(targetUser, BuildImpersonatorClaims(_currentUser.Id, _currentUser.TenantId));
        }
    }

    public virtual async Task<ImpersonationTarget> CreateDelegationImpersonationAsync(Guid delegationId)
    {
        var currentUserId = _currentUser.GetId();
        var manager = LazyServiceProvider.LazyGetRequiredService<IdentityUserDelegationManager>();
        var delegation = await manager.FindActiveDelegationByIdAsync(delegationId);
        if (delegation == null || delegation.TargetUserId != currentUserId)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.DelegationNotActive);
        }

        IdentityUser? sourceUser;
        using (_dataFilter.Disable<IMultiTenant>())
        {
            sourceUser = await _userManager.FindByIdAsync(delegation.SourceUserId.ToString());
        }

        if (sourceUser == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
        }

        if (!IsAccountUsable(sourceUser))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
        }

        if (CurrentTenant.Id != null && sourceUser.TenantId != CurrentTenant.Id)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonationTargetUserNotFound);
        }

        return new ImpersonationTarget(sourceUser, BuildImpersonatorClaims(currentUserId, CurrentTenant.Id));
    }

    public virtual async Task<IdentityUser> GetImpersonatorUserOrThrowAsync()
    {
        var impersonatorUserId = _currentUser.FindClaimValue(AbpClaimTypes.ImpersonatorUserId);
        if (impersonatorUserId.IsNullOrWhiteSpace())
        {
            throw new AbpAuthorizationException(_localizer["Account:NotInImpersonation"]);
        }

        using (_dataFilter.Disable<IMultiTenant>())
        {
            var originalUser = await _userManager.FindByIdAsync(impersonatorUserId);
            if (originalUser == null)
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonatorUserNotFound);
            }

            if (!IsAccountUsable(originalUser))
            {
                throw new BusinessException(AbpAdminDomainErrorCodes.Account.ImpersonatorUserNotFound);
            }

            return originalUser;
        }
    }

    protected virtual bool IsAccountUsable(IdentityUser user)
    {
        if (!user.IsActive)
        {
            return false;
        }

        var lockoutEnd = user.LockoutEnd;
        return !(lockoutEnd.HasValue && lockoutEnd.Value > LazyServiceProvider.LazyGetRequiredService<IClock>().Now);
    }

    public virtual List<Claim> BuildImpersonatorClaims(Guid? impersonatorUserId, Guid? impersonatorTenantId)
    {
        var claims = new List<Claim>();
        if (impersonatorUserId.HasValue)
        {
            claims.Add(new Claim(AbpClaimTypes.ImpersonatorUserId, impersonatorUserId.Value.ToString()));
        }
        if (impersonatorTenantId.HasValue)
        {
            claims.Add(new Claim(AbpClaimTypes.ImpersonatorTenantId, impersonatorTenantId.Value.ToString()));
        }
        return claims;
    }
}

public class ImpersonationTarget
{
    public IdentityUser User { get; }

    public List<Claim> ImpersonatorClaims { get; }

    public ImpersonationTarget(IdentityUser user, List<Claim> impersonatorClaims)
    {
        User = user;
        ImpersonatorClaims = impersonatorClaims;
    }
}
