using Volo.Abp.Application.Dtos;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Identity;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace AbpAdmin.Account;

/// <summary>关联账号仅限同一租户。切换时令牌端点会重新核验关联关系。</summary>
[Authorize]
public class AccountLinkAppService : AbpAdminAppService, IAccountLinkAppService
{
    private readonly IdentityUserManager _userManager;
    private readonly IIdentityUserRepository _userRepository;
    private readonly Volo.Abp.Domain.Repositories.IRepository<IdentityUser, Guid> _userQueryRepository;
    private readonly IdentityLinkUserManager _linkUserManager;
    private readonly IIdentityLinkUserRepository _linkUserRepository;
    private readonly LinkedAccountTokenExchanger _tokenExchanger;

    public ICurrentAccessTokenProvider AccessTokenProvider { get; set; } = new NullCurrentAccessTokenProvider();

    public AccountLinkAppService(
        IdentityUserManager userManager,
        IIdentityUserRepository userRepository,
        Volo.Abp.Domain.Repositories.IRepository<IdentityUser, Guid> userQueryRepository,
        IdentityLinkUserManager linkUserManager,
        IIdentityLinkUserRepository linkUserRepository,
        LinkedAccountTokenExchanger tokenExchanger)
    {
        _userManager = userManager;
        _userRepository = userRepository;
        _userQueryRepository = userQueryRepository;
        _linkUserManager = linkUserManager;
        _linkUserRepository = linkUserRepository;
        _tokenExchanger = tokenExchanger;
    }

    public virtual async Task<PagedResultDto<LinkedAccountDto>> QueryAsync(GridQueryInput input)
    {
        var rows = await GetListAsync();
        var grid = new GridQueryDefinition<LinkedAccountDto>()
            .SearchableField("userName", x => x.UserName)
            .SearchableField("emailAddress", x => x.EmailAddress);
        return grid.ReadSnapshot(rows, input, "userName", x => x.LinkId);
    }

    public virtual async Task<IReadOnlyList<LinkedAccountDto>> GetListAsync()
    {
        var currentUserId = CurrentUser.GetId();
        var links = await _linkUserManager.GetListAsync(
            new IdentityLinkUserInfo(currentUserId, CurrentTenant.Id));

        var otherIds = links
            .Select(l => l.SourceUserId == currentUserId ? l.TargetUserId : l.SourceUserId)
            .Distinct()
            .ToList();

        var usersById = new Dictionary<Guid, IdentityUser>();
        if (otherIds.Count > 0)
        {
            var queryable = await _userQueryRepository.GetQueryableAsync();
            var peers = await AsyncExecuter.ToListAsync(
                queryable.Where(u => u.TenantId == CurrentTenant.Id && otherIds.Contains(u.Id)));
            usersById = peers.ToDictionary(u => u.Id);
        }

        var result = new List<LinkedAccountDto>();
        foreach (var link in links)
        {
            var otherId = link.SourceUserId == currentUserId ? link.TargetUserId : link.SourceUserId;
            if (!usersById.TryGetValue(otherId, out var other))
            {
                Logger.LogWarning("关联账号记录 {LinkId} 的对端用户 {UserId} 无法在当前租户解析，已跳过", link.Id, otherId);
                continue;
            }

            result.Add(MapToDto(link, other));
        }

        return result;
    }

    public virtual async Task<LinkedAccountDto> LinkAsync(LinkAccountInput input)
    {
        var currentUser = await _userManager.GetByIdAsync(EmployeeSessionGuard.RequireDirectSignIn(CurrentUser));
        var registry = LazyServiceProvider.LazyGetRequiredService<EmployeeRegistry>();

        var target = await _userManager.FindByNameAsync(input.UserNameOrEmail)
                     ?? await _userRepository.FindByNormalizedEmailAsync(input.UserNameOrEmail.ToUpperInvariant());

        if (target == null)
        {
            await DenyLinkAsync(input.Password, passwordHash: null);
        }

        if (target!.Id == currentUser.Id)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountSelfNotAllowed);
        }

        if (target.TenantId != CurrentTenant.Id)
        {
            await DenyLinkAsync(input.Password, target.PasswordHash);
        }

        if (!target.IsActive || await _userManager.IsLockedOutAsync(target) ||
            !await registry.CanLinkAccountAsync(currentUser.Id) || !await registry.CanLinkAccountAsync(target.Id))
        {
            await DenyLinkAsync(input.Password, target.PasswordHash);
        }

        if (!await _userManager.CheckPasswordAsync(target, input.Password))
        {
            await _userManager.AccessFailedAsync(target);
            await DenyLinkAsync(input.Password, passwordHash: null);
        }
        await _userManager.ResetAccessFailedCountAsync(target);

        var me = new IdentityLinkUserInfo(currentUser.Id, currentUser.TenantId);
        var other = new IdentityLinkUserInfo(target.Id, target.TenantId);

        var existing = await _linkUserRepository.FindAsync(me, other)
                       ?? await _linkUserRepository.FindAsync(other, me);
        if (existing != null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountAlreadyLinked);
        }

        await _linkUserManager.LinkAsync(me, other);

        Logger.LogInformation("用户 {UserId} 已关联账号 {TargetUserId}", currentUser.Id, target.Id);

        var link = (await _linkUserRepository.FindAsync(me, other))!;

        return MapToDto(link, target);
    }

    public virtual async Task DeleteAsync(Guid id)
    {
        var link = await GetLinkForCurrentUserOrThrowAsync(id);
        await _linkUserRepository.DeleteAsync(link);

        Logger.LogInformation("用户 {UserId} 已解除关联账号 {LinkId}",
            CurrentUser.GetId(), link.Id);
    }

    public virtual async Task<ImpersonationResultDto> SwitchAsync(Guid id)
    {
        var link = await GetLinkForCurrentUserOrThrowAsync(id);
        var targetUserId = link.SourceUserId == CurrentUser.GetId() ? link.TargetUserId : link.SourceUserId;

        return await _tokenExchanger.ExchangeAsync(
            targetUserId,
            AccessTokenProvider.GetAccessToken()!,
            CurrentUser.FindClaimValue("client_id"),
            CurrentTenant.Id,
            GetRequestAbortedOrNone());
    }

    private async Task<IdentityLinkUser> GetLinkForCurrentUserOrThrowAsync(Guid id)
    {
        var currentUserId = CurrentUser.GetId();
        var links = await _linkUserManager.GetListAsync(
            new IdentityLinkUserInfo(currentUserId, CurrentTenant.Id));

        var link = links.FirstOrDefault(l => l.Id == id);
        if (link == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountNotFound);
        }

        return link;
    }

    private async Task DenyLinkAsync(string password, string? passwordHash)
    {
        await AccountAntiEnumeration.DelayAsync();

        var probe = new IdentityUser(Guid.NewGuid(), "link-probe", "link-probe@invalid.local");
        _userManager.PasswordHasher.VerifyHashedPassword(
            probe, passwordHash ?? DummyPasswordHash.Value, password);

        throw new BusinessException(AbpAdminDomainErrorCodes.Account.LinkedAccountInvalidCredentials);
    }

    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new Microsoft.AspNetCore.Identity.PasswordHasher<Volo.Abp.Identity.IdentityUser>()
            .HashPassword(new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), "link-probe", "link-probe@invalid.local"),
                "Link@Probe#2026"));

    private static LinkedAccountDto MapToDto(IdentityLinkUser link, IdentityUser other)
    {
        return new LinkedAccountDto
        {
            LinkId = link.Id,
            UserId = other.Id,
            UserName = other.UserName,
            EmailAddress = other.Email ?? string.Empty,
            TenantId = other.TenantId
        };
    }
}
