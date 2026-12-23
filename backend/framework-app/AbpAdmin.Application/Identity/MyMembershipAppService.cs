using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.OperationLogs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

/// <summary>只接受本人直接登录的员工会话和来自会员端的短期一次性证明。</summary>
[Authorize]
public class MyMembershipAppService(
    IRepository<EmployeeAccess, Guid> employees, IReadOnlyRepository<MemberAccount, Guid> members,
    IRepository<MemberLinkChallenge, Guid> challenges, IMemberLock memberLock, IDirectUserPermissionTarget target)
    : AbpAdminAppService, IMyMembershipAppService
{
    [HttpGet("/api/app/my-membership")]
    public virtual async Task<MyMembershipDto> GetAsync()
    {
        var id = EmployeeSessionGuard.RequireDirectSignIn(CurrentUser);
        return new MyMembershipDto { MemberId = (await GetEmployeeAsync(id)).MemberId };
    }

    [HttpPost("/api/app/my-membership/connect")]
    [DisableAuditing]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("会员管理", "本人关联", Success = "员工关联了本人的会员账号")]
    public virtual async Task ConnectAsync(ConnectMemberInput input)
    {
        var id = EmployeeSessionGuard.RequireDirectSignIn(CurrentUser);
        var tenant = CurrentTenant.Id;
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(input.Code)));
        await target.LockAsync(id);
        var employee = await GetEmployeeAsync(id);
        if (employee.MemberId.HasValue) throw new BusinessException(ClientErrorCodes.Conflict);

        var challenge = await challenges.FindAsync(c => c.TenantId == tenant && c.Digest == digest);
        if (challenge == null || challenge.ExpiresAt <= DateTime.UtcNow)
            throw new BusinessException(ClientErrorCodes.ValidationFailed);
        await memberLock.AcquireAsync(challenge.Id);
        var member = await members.GetAsync(challenge.Id);
        if (member.TenantId != tenant || !member.IsEnabled || member.Version != challenge.MemberVersion || challenge.ExpiresAt <= DateTime.UtcNow ||
            await employees.AnyAsync(e => e.TenantId == tenant && e.MemberId == member.Id))
            throw new BusinessException(ClientErrorCodes.ValidationFailed);

        await challenges.DeleteAsync(challenge, autoSave: true);
        employee.Link(member);
        await employees.UpdateAsync(employee, autoSave: true);
    }

    private async Task<EmployeeAccess> GetEmployeeAsync(Guid id) =>
        await employees.FindAsync(e => e.Id == id && e.TenantId == CurrentTenant.Id && e.IsEnabled)
        ?? throw new BusinessException(ClientErrorCodes.Forbidden);
}
