using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.IpRegions;
using AbpAdmin.OperationLogs;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

[Authorize(AbpAdminPermissions.Sessions.Default)]
public class IdentitySessionAppService : AbpAdminAppService, IIdentitySessionAppService
{
    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IdentitySessionManager _sessionManager;
    private readonly IIpLocationResolver _ipLocationResolver;

    public IdentitySessionAppService(
        IIdentitySessionRepository sessionRepository,
        IdentitySessionManager sessionManager,
        IIpLocationResolver ipLocationResolver)
    {
        _sessionRepository = sessionRepository;
        _sessionManager = sessionManager;
        _ipLocationResolver = ipLocationResolver;
    }

    private sealed class SessionRow
    {
        public required IdentitySession Session { get; init; }
        public string? DisplayName { get; init; }
    }

    public virtual async Task<PagedResultDto<IdentitySessionDto>> QueryAsync(GridQueryInput input)
    {
        var sessions = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<IdentitySession, Guid>>().GetQueryableAsync();
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var query = from session in sessions
                    from user in users.Where(x => x.User.Id == session.UserId && x.User.TenantId == session.TenantId)
                        .DefaultIfEmpty()
                    select new SessionRow { Session = session, DisplayName = user.DisplayName };
        var grid = new GridQueryDefinition<SessionRow>()
            .SearchableField("userDisplayName", x => x.DisplayName)
            .SearchableField("userId", x => x.Session.UserId)
            .SearchableField("device", x => x.Session.Device)
            .SearchableField("clientId", x => x.Session.ClientId)
            .SearchableField("sessionId", x => x.Session.SessionId)
            .SearchableField("ipAddresses", x => x.Session.IpAddresses)
            .Field("signedIn", x => x.Session.SignedIn)
            .Field("lastAccessed", x => x.Session.LastAccessed);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "signedIn", true,
            x => x.Session.Id, x => Map(x.Session, x.DisplayName));
        await AttachRegionsAsync(page.Items);
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<IdentitySessionDto>> GetListAsync(GetIdentitySessionListInput input)
    {
        var count = await _sessionRepository.GetCountAsync(input.UserId, input.Device, input.ClientId);
        var items = await _sessionRepository.GetListAsync(
            input.Sorting,
            input.MaxResultCount,
            input.SkipCount,
            input.UserId,
            input.Device,
            input.ClientId);

        if (items.Count == 0) return new(count, []);
        var userIds = items.Select(x => x.UserId).Distinct().ToList();
        var users = await LazyServiceProvider.LazyGetRequiredService<IAdminGridProjections>().UsersAsync();
        var names = await AsyncExecuter.ToListAsync(users.Where(x => userIds.Contains(x.User.Id))
            .Select(x => new { x.User.Id, x.User.TenantId, x.DisplayName }));
        var byUser = names.ToDictionary(x => (x.TenantId, x.Id), x => x.DisplayName);
        var dtos = items.Select(x => Map(x, byUser.GetValueOrDefault((x.TenantId, x.UserId)))).ToList();
        await AttachRegionsAsync(dtos);
        return new PagedResultDto<IdentitySessionDto>(count, dtos);
    }

    private static IdentitySessionDto Map(IdentitySession x, string? displayName) => new IdentitySessionDto
    {
        Id = x.Id,
        SessionId = x.SessionId,
        UserId = x.UserId,
        UserDisplayName = displayName,
        Device = x.Device,
        DeviceInfo = x.DeviceInfo,
        ClientId = x.ClientId,
        IpAddresses = x.IpAddresses,
        SignedIn = x.SignedIn,
        LastAccessed = x.LastAccessed
    };

    private async Task AttachRegionsAsync(IReadOnlyList<IdentitySessionDto> dtos)
    {
        var lastIps = dtos
            .Select(x => LastIpOf(x.IpAddresses))
            .Where(ip => ip != null)
            .Distinct()
            .ToList();
        if (lastIps.Count > 0)
        {
            var regionMap = await _ipLocationResolver.ResolveManyAsync(lastIps!);
            foreach (var dto in dtos)
            {
                var lastIp = LastIpOf(dto.IpAddresses);
                if (lastIp != null && regionMap.TryGetValue(lastIp, out var region))
                {
                    dto.IpRegion = region;
                }
            }
        }
    }

    private static string? LastIpOf(string? ipAddresses) => ipAddresses?
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .LastOrDefault();

    [Authorize(AbpAdminPermissions.Sessions.Revoke)]
    public virtual async Task RevokeAsync(Guid id)
    {
        await _sessionManager.RevokeAsync(id);
    }

    /// <summary>吊销指定用户的全部会话。</summary>
    [Authorize(AbpAdminPermissions.Sessions.Revoke)]
    [OperationLog("会话管理", "吊销用户全部会话", BizNo = "{{userId}}", Success = "吊销了用户 {{user(userId)}} 的全部会话")]
    public virtual async Task RevokeAllByUserAsync(Guid userId)
    {
        await _sessionManager.RevokeAllForUserAsync(userId);
    }
}
