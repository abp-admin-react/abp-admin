using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.ClientErrors;
using AbpAdmin.Desensitization;
using AbpAdmin.Grids;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

[Authorize(AbpAdminPermissions.Members.Default)]
public class MemberDirectoryAppService(
    IRepository<MemberAccount, Guid> members, IRepository<EmployeeAccess, Guid> employees,
    IRepository<MemberLinkChallenge, Guid> challenges, IMemberLock memberLock)
    : AbpAdminAppService, IMemberDirectoryAppService
{
    private static readonly MaskedAttribute EmailMask = new(MaskKindEnum.Email);

    [HttpPost("/api/app/member-directory/query")]
    public virtual async Task<PagedResultDto<MemberRowDto>> QueryAsync(GridQueryInput input)
    {
        var tenant = CurrentTenant.Id;
        var query = (await members.GetQueryableAsync()).Where(m => m.TenantId == tenant);
        var grid = new GridQueryDefinition<MemberAccount>()
            .SearchableField("nickname", m => m.Nickname)
            .SearchableField("id", m => m.Id)
            .Field("isEnabled", m => m.IsEnabled)
            .Field("creationTime", m => m.CreationTime);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "creationTime", true, m => m.Id,
            m => new MemberRowDto
            {
                Id = m.Id, Nickname = m.Nickname, MaskedEmail = StringMasker.Mask(m.Email, EmailMask)!,
                IsEnabled = m.IsEnabled, Version = m.Version, CreationTime = m.CreationTime
            });
        var ids = page.Items.Select(m => m.Id).ToArray();
        if (ids.Length != 0)
        {
            var links = (await employees.GetListAsync(e => e.TenantId == tenant &&
                            e.MemberId.HasValue && ids.Contains(e.MemberId.Value)))
                .ToDictionary(e => e.MemberId!.Value, e => e.Id);
            var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>()
                .UserDisplayNamesAsync(links.Values.Select(id => (Guid?)id));
            foreach (var row in page.Items)
            {
                row.IsLinked = links.TryGetValue(row.Id, out var id);
                if (row.IsLinked && names.TryGetValue(id, out var name))
                {
                    row.EmployeeId = id;
                    row.EmployeeDisplayName = name;
                }
            }
        }
        return new(page.TotalCount, page.Items);
    }

    [HttpPut("/api/app/member-directory/{id}/status")]
    [Authorize(AbpAdminPermissions.Members.ManageStatus)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("会员管理", "变更会员状态", BizNo = "{{id}}", Success = "变更了会员 {{id}} 的登录状态")]
    public virtual async Task UpdateStatusAsync(Guid id, ChangeMemberStatusInput input)
    {
        var (member, _) = await GetForChangeAsync(id, input.ExpectedVersion);
        if (member.IsEnabled == input.Enabled) return;
        member.ChangeStatus(input.Enabled!.Value);
        await members.UpdateAsync(member);
        await DeleteChallengeAsync(id);
    }

    [HttpPost("/api/app/member-directory/{id}/unlink")]
    [Authorize(AbpAdminPermissions.Members.Unlink)]
    [Authorize(IdentityPermissions.Users.Default)]
    [UnitOfWork(isTransactional: true)]
    [OperationLog("会员管理", "解除员工关联", BizNo = "{{id}}", Success = "解除了会员 {{id}} 的员工关联")]
    public virtual async Task UnlinkAsync(Guid id, UnlinkMemberInput input)
    {
        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(input.EmployeeId!.Value);
        var (_, link) = await GetForChangeAsync(id, input.ExpectedVersion);
        if (link == null || link.Id != input.EmployeeId) throw new BusinessException(ClientErrorCodes.Conflict);
        link.Unlink();
        await employees.UpdateAsync(link);
        await DeleteChallengeAsync(id);
    }

    private async Task<(MemberAccount, EmployeeAccess?)> GetForChangeAsync(Guid id, Guid? expectedVersion)
    {
        var operatorId = EmployeeSessionGuard.RequireDirectSignIn(CurrentUser);
        await memberLock.AcquireAsync(id);
        var member = await members.GetAsync(m => m.Id == id && m.TenantId == CurrentTenant.Id);
        var link = await employees.FindAsync(e => e.MemberId == id && e.TenantId == CurrentTenant.Id);
        if (link?.Id == operatorId) throw new BusinessException(ClientErrorCodes.Forbidden);
        if (member.Version != expectedVersion) throw new BusinessException(ClientErrorCodes.Conflict);
        return (member, link);
    }

    private Task DeleteChallengeAsync(Guid id) =>
        challenges.DeleteAsync(c => c.Id == id && c.TenantId == CurrentTenant.Id);
}
