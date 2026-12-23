using Volo.Abp.Application.Dtos;
using AbpAdmin.Grids;
using AbpAdmin.Identity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace AbpAdmin.Account;

[Authorize]
public class IdentityUserDelegationAppService : AbpAdminAppService, IIdentityUserDelegationAppService
{
    private readonly IdentityUserDelegationManager _delegationManager;
    private readonly IAccountProAppService _accountProAppService;

    public IdentityUserDelegationAppService(
        IdentityUserDelegationManager delegationManager,
        IAccountProAppService accountProAppService)
    {
        _delegationManager = delegationManager;
        _accountProAppService = accountProAppService;
    }

    public virtual async Task<PagedResultDto<IdentityUserDelegationDto>> QuerySentAsync(GridQueryInput input)
    {
        var rows = await GetDelegatedToOthersAsync();
        var grid = new GridQueryDefinition<IdentityUserDelegationDto>()
            .SearchableField("targetUserName", x => x.TargetUserName)
            .Field("startTime", x => x.StartTime)
            .Field("endTime", x => x.EndTime);
        return grid.ReadSnapshot(rows, input, "targetUserName", x => x.Id);
    }

    public virtual async Task<List<IdentityUserDelegationDto>> GetDelegatedToOthersAsync()
    {
        var list = await _delegationManager.GetListAsync(CurrentUser.GetId(), targetUserId: null);
        var dtos = list.Select(Map).ToList();
        await FillUserNamesAsync(dtos);
        return dtos;
    }

    public virtual async Task<PagedResultDto<IdentityUserDelegationDto>> QueryReceivedAsync(GridQueryInput input)
    {
        var rows = await GetDelegatedToMeAsync();
        var grid = new GridQueryDefinition<IdentityUserDelegationDto>()
            .SearchableField("sourceUserName", x => x.SourceUserName)
            .Field("endTime", x => x.EndTime);
        return grid.ReadSnapshot(rows, input, "sourceUserName", x => x.Id);
    }

    public virtual async Task<List<IdentityUserDelegationDto>> GetDelegatedToMeAsync()
    {
        var list = await _delegationManager.GetActiveDelegationsAsync(CurrentUser.GetId());
        var dtos = list.Select(Map).ToList();
        await FillUserNamesAsync(dtos);
        return dtos;
    }

    public virtual async Task<IdentityUserDelegationDto> DelegateAsync(CreateUserDelegationInput input)
    {
        if (input.TargetUserId == CurrentUser.GetId())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.CannotDelegateToSelf);
        }

        if (input.EndTime <= input.StartTime)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.InvalidDelegationPeriod);
        }

        await LazyServiceProvider.LazyGetRequiredService<EmployeeDirectory>().EnsureVisibleAsync(input.TargetUserId);

        await _delegationManager.DelegateNewUserAsync(
            CurrentUser.GetId(),
            input.TargetUserId,
            input.StartTime,
            input.EndTime);

        if (CurrentUnitOfWork != null)
        {
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        var list = await _delegationManager.GetListAsync(CurrentUser.GetId(), input.TargetUserId);
        var delegation = list
            .Where(x => x.TargetUserId == input.TargetUserId)
            .OrderByDescending(x => x.StartTime)
            .FirstOrDefault()
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.Account.DelegationNotFound);

        var dto = Map(delegation);
        await FillUserNamesAsync(new List<IdentityUserDelegationDto> { dto });
        return dto;
    }

    public virtual async Task DeleteAsync(Guid id)
    {
        var list = await _delegationManager.GetListAsync(CurrentUser.GetId(), targetUserId: null);
        if (list.All(x => x.Id != id))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.DelegationNotFound);
        }

        await _delegationManager.DeleteDelegationAsync(id, CurrentUser.GetId());
    }

    public virtual Task<ImpersonationResultDto> StartAsync(Guid id)
    {
        return _accountProAppService.StartDelegationAsync(id);
    }

    private IdentityUserDelegationDto Map(IdentityUserDelegation entity)
    {
        var now = Clock.Now;
        return new IdentityUserDelegationDto
        {
            Id = entity.Id,
            SourceUserId = entity.SourceUserId,
            TargetUserId = entity.TargetUserId,
            StartTime = entity.StartTime,
            EndTime = entity.EndTime,
            IsActive = entity.StartTime <= now && now <= entity.EndTime
        };
    }

    private async Task FillUserNamesAsync(List<IdentityUserDelegationDto> list)
    {
        var ids = list.SelectMany(item => new[] { item.SourceUserId, item.TargetUserId });
        var names = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UserDisplayNamesAsync(ids);
        names[CurrentUser.GetId()] = CurrentUser.UserName;

        foreach (var item in list)
        {
            if (item.SourceUserId is { } source && names.TryGetValue(source, out var sourceName))
                item.SourceUserName = sourceName;
            else item.SourceUserId = null;
            if (item.TargetUserId is { } target && names.TryGetValue(target, out var targetName))
                item.TargetUserName = targetName;
            else item.TargetUserId = null;
        }
    }
}
