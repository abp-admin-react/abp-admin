using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

[Authorize(IdentityPermissions.Users.Update)]
[Authorize(AbpAdminPermissions.Identity.Users.ManageAccess)]
public class EmployeeAccessAppService(
    IRepository<EmployeeAccess, Guid> employees, IdentityUserManager users, IdentitySessionManager sessions,
    EmployeeRegistry registry, IDirectUserPermissionTarget target, IPermissionGrantRepository grants)
    : AbpAdminAppService, IEmployeeAccessAppService
{
    [UnitOfWork(isTransactional: true)]
    [HttpPut("/api/app/employee-access/{id}")]
    [OperationLog("员工账号", "变更后台准入", BizNo = "{{id}}", Success = "变更了员工 {{user(id)}} 的后台准入")]
    public virtual async Task UpdateAsync(Guid id, ChangeEmployeeAccessInput input)
    {
        if (EmployeeSessionGuard.RequireDirectSignIn(CurrentUser) == id)
            throw new BusinessException(ClientErrorCodes.Forbidden);
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(id,
            IdentityPermissions.Users.Update, AbpAdminPermissions.Identity.Users.ManageAccess);
        await target.LockAsync(id);
        var employee = await employees.FindAsync(e => e.Id == id && e.TenantId == CurrentTenant.Id);
        var user = await users.GetByIdAsync(id);
        if (employee?.IsBuiltIn == true) throw new BusinessException(ClientErrorCodes.Forbidden);
        if (!OrganizationUnitRoleConferralGuard.IsPrivilegedOperator(CurrentUser.Roles))
        {
            var roles = await users.GetRolesAsync(user);
            if (roles.Except(CurrentUser.Roles, StringComparer.OrdinalIgnoreCase).Any() ||
                (await grants.GetListAsync("U", id.ToString())).Any(row => row.TenantId == CurrentTenant.Id))
                throw new BusinessException(ClientErrorCodes.Forbidden);
        }
        if (employee?.SessionVersion != input.ExpectedVersion)
            throw new BusinessException(ClientErrorCodes.Conflict);
        if (employee == null)
        {
            if (input.Enabled != true) throw new BusinessException(ClientErrorCodes.Conflict);
            await registry.EnrollAsync(id);
        }
        else
        {
            if (employee.IsEnabled == input.Enabled) return;
            employee.ChangeAdmission(input.Enabled!.Value);
            await employees.UpdateAsync(employee);
        }

        (await users.UpdateSecurityStampAsync(user)).CheckErrors();
        await sessions.RevokeAllForUserAsync(id);
    }
}
