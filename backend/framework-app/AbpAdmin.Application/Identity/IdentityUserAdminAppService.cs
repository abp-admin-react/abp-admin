using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Permissions;
using AbpAdmin.OperationLogs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Data;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace AbpAdmin.Identity;

[Authorize(IdentityPermissions.Users.Default)]
public class IdentityUserAdminAppService : AbpAdminAppService, IIdentityUserAdminAppService
{
    private const int TwoFactorStatusBatchLimit = 200;

    private EmployeeDirectory Directory => LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>();
    private readonly IdentityUserManager _userManager;
    private readonly IUserDirectRoleNameLookup _directRoleNameLookup;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IPermissionChecker _permissionChecker;

    public IdentityUserAdminAppService(
        IdentityUserManager userManager,
        IUserDirectRoleNameLookup directRoleNameLookup,
        IBackgroundJobManager backgroundJobManager,
        IPermissionChecker permissionChecker)
    {
        _userManager = userManager;
        _directRoleNameLookup = directRoleNameLookup;
        _backgroundJobManager = backgroundJobManager;
        _permissionChecker = permissionChecker;
    }

    /// <summary>
    /// 读取可见员工的直接角色，供编辑表单使用。
    /// </summary>
    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(IdentityPermissions.Users.ManageRoles)]
    public virtual async Task<ListResultDto<string>> GetDirectRoleNamesAsync(Guid id)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, IdentityPermissions.Users.ManageRoles);
        var names = await _directRoleNameLookup.GetAsync(id);
        return new ListResultDto<string>(names.ToList());
    }

    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.Identity.Users.ViewSecurity)]
    [OperationLog("身份管理", "锁定用户", BizNo = "{{id}}", Success = "锁定了用户 {{user(id)}}")]
    public virtual async Task LockAsync(Guid id)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, AbpAdminPermissions.Identity.Users.ViewSecurity);
        if (await LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().IsBuiltInAsync(id))
            throw new BusinessException(ClientErrorCodes.Forbidden);
        var user = await _userManager.GetByIdAsync(id);
        ThrowIfFailed(await _userManager.SetLockoutEnabledAsync(user, true));
        ThrowIfFailed(await _userManager.SetLockoutEndDateAsync(
            user,
            new DateTimeOffset(Clock.Now).AddYears(AbpAdmin.Account.AbpAdminAccountConsts.LockoutDurationYears)));
    }

    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.Identity.Users.ViewSecurity)]
    [OperationLog("身份管理", "解锁用户", BizNo = "{{id}}", Success = "解锁了用户 {{user(id)}}")]
    public virtual async Task UnlockAsync(Guid id)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, AbpAdminPermissions.Identity.Users.ViewSecurity);
        var user = await _userManager.GetByIdAsync(id);
        ThrowIfFailed(await _userManager.SetLockoutEndDateAsync(user, null));
    }

    /// <summary>后台导出用户，完成后发送邮件通知。</summary>
    [Authorize(AbpAdminPermissions.Identity.Users.Export)]
    [OperationLog("身份管理", "导出用户", Success = "发起了用户导出（筛选：{{filter}}）")]
    public virtual async Task<UserExportResultDto> EnqueueExportAsync(string? filter)
    {
        var fields = await EmployeeFields.ReadAsync(_permissionChecker);

        await _backgroundJobManager.EnqueueAsync(
            new UserExportJobArgs
            {
                TenantId = CurrentTenant.Id,
                UserId = CurrentUser.GetId(),
                Filter = filter,
                AccessDigest = await UserExportJobArgs.GetAccessDigestAsync(
                    LazyServiceProvider.LazyGetRequiredService<AbpAdmin.DataScopes.ICurrentDataScopeProvider>()),
                MaskSensitive = !fields.Contact,
                IncludeSecurity = fields.Security,
                StatusAsOf = new DateTimeOffset(Clock.Now)
            });
        return UserExportResultDto.Queued();
    }


    /// <summary>
    /// 批量获取授权名单内的双因素认证状态。
    /// </summary>
    [Authorize(AbpAdminPermissions.Identity.Users.ViewSecurity)]
    public virtual async Task<List<UserTwoFactorStatusDto>> GetTwoFactorStatusesAsync(GetUserTwoFactorStatusesInput input)
    {
        var ids = input.UserIds.Distinct().Take(TwoFactorStatusBatchLimit).ToList();
        if (ids.Count == 0)
        {
            return new List<UserTwoFactorStatusDto>();
        }

        var users = await AsyncExecuter.ToListAsync((await Directory.QueryAsync(AbpAdminPermissions.Identity.Users.ViewSecurity)).Where(u => ids.Contains(u.Id)));
        return users
            .Select(u => new UserTwoFactorStatusDto
            {
                UserId = u.Id,
                TwoFactorEnabled = u.TwoFactorEnabled
            })
            .ToList();
    }

    /// <summary>获取当前登录账户状态。</summary>
    [AllowAnonymous]
    public virtual async Task<AccountStatusDto> GetCurrentAccountStatusAsync()
    {
        if (!CurrentUser.IsAuthenticated)
        {
            throw new Volo.Abp.Authorization.AbpAuthorizationException();
        }

        var user = await _userManager.GetByIdAsync(CurrentUser.GetId());

        var status = new AccountStatusDto { Nickname = user.GetProperty<string>(UserNickname.PropertyName) };
        if (user.ShouldChangePasswordOnNextLogin)
        {
            status.ShouldChangePassword = true;
            status.Reason = L["AccountStatus:AdminForceChangePassword"];
        }
        else if (!user.IsExternal && await _userManager.ShouldPeriodicallyChangePasswordAsync(user))
        {
            status.ShouldChangePassword = true;
            status.Reason = L["AccountStatus:PasswordExpired"];
        }
        return status;
    }

    /// <summary>要求指定用户下次登录时修改密码。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.Identity.Users.ViewSecurity)]
    [OperationLog("身份管理", "强制修改密码", BizNo = "{{id}}", Success = "要求用户 {{user(id)}} 下次登录时修改密码")]
    public virtual async Task RequireChangePasswordOnNextLoginAsync(Guid id)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, AbpAdminPermissions.Identity.Users.ViewSecurity);
        if (await LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().IsBuiltInAsync(id))
            throw new BusinessException(ClientErrorCodes.Forbidden);
        var user = await _userManager.GetByIdAsync(id);
        user.SetShouldChangePasswordOnNextLogin(true);
        ThrowIfFailed(await _userManager.UpdateAsync(user));
    }

    /// <summary>设置用户的双因素认证状态，启用前须具备已确认的验证方式。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    [Authorize(AbpAdminPermissions.Identity.Users.ViewSecurity)]
    [OperationLog("身份管理", "设置双因素认证", BizNo = "{{id}}", Success = "设置了用户 {{user(id)}} 的双因素认证")]
    public virtual async Task SetTwoFactorEnabledAsync(Guid id, SetUserTwoFactorEnabledDto input)
    {
        await Directory.EnsureVisibleAsync(id, IdentityPermissions.Users.Update, AbpAdminPermissions.Identity.Users.ViewSecurity);
        if (await LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>().IsBuiltInAsync(id))
            throw new BusinessException(ClientErrorCodes.Forbidden);
        var user = await _userManager.GetByIdAsync(id);

        if (input.Enabled)
        {
            TwoFactorGuard.EnsureCanEnable(user);
        }

        ThrowIfFailed(await _userManager.SetTwoFactorEnabledAsync(user, input.Enabled));
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new UserFriendlyException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}
