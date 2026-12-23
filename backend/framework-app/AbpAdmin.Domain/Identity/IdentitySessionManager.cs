using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Settings;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

public class IdentitySessionManager : DomainService
{
    public static readonly TimeSpan TouchMinInterval = TimeSpan.FromMinutes(1);

    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IRepository<IdentitySession, Guid> _sessionQueryable;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IdentityDynamicClaimsPrincipalContributorCache _dynamicClaimsCache;

    public IdentitySessionManager(
        IIdentitySessionRepository sessionRepository,
        IRepository<IdentitySession, Guid> sessionQueryable,
        IAsyncQueryableExecuter asyncExecuter,
        IdentityDynamicClaimsPrincipalContributorCache dynamicClaimsCache)
    {
        _sessionRepository = sessionRepository;
        _sessionQueryable = sessionQueryable;
        _asyncExecuter = asyncExecuter;
        _dynamicClaimsCache = dynamicClaimsCache;
    }

    public virtual async Task<IdentitySession?> FindBySessionIdAsync(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return null;
        }

        return await _sessionRepository.FindAsync(sessionId);
    }

    public virtual async Task<IdentitySession> CreateAsync(
        Guid userId,
        string sessionId,
        string device,
        string? deviceInfo,
        string? clientId,
        string? ipAddresses)
    {
        var existing = await FindBySessionIdAsync(sessionId);
        if (existing != null)
        {
            return await UpdateAccessAsync(existing, ipAddresses);
        }

        var session = new IdentitySession(
            GuidGenerator.Create(),
            sessionId,
            device,
            deviceInfo,
            userId,
            CurrentTenant.Id,
            clientId,
            ipAddresses,
            Clock.Now);

        await _sessionRepository.InsertAsync(session);

        await EnforceConcurrentLoginPolicyAsync(session);

        return session;
    }

    public virtual async Task<IdentitySession?> RenewAsync(
        Guid userId,
        string sessionId,
        string? ipAddresses)
    {
        var existing = await FindBySessionIdAsync(sessionId);
        if (existing == null || existing.UserId != userId)
        {
            return null;
        }

        return await UpdateAccessAsync(existing, ipAddresses);
    }

    private async Task<IdentitySession> UpdateAccessAsync(IdentitySession existing, string? ipAddresses)
    {
        existing.UpdateLastAccessedTime(Clock.Now);
        if (!string.IsNullOrWhiteSpace(ipAddresses))
        {
            existing.SetIpAddresses(ipAddresses.Split(',', StringSplitOptions.RemoveEmptyEntries));
        }

        await _sessionRepository.UpdateAsync(existing);
        return existing;
    }

    protected virtual async Task EnforceConcurrentLoginPolicyAsync(IdentitySession session)
    {
        var settingProvider = LazyServiceProvider.LazyGetRequiredService<ISettingProvider>();
        var modeText = await settingProvider.GetOrNullAsync(AbpAdminSettings.Account.PreventConcurrentLoginMode)
                       ?? PreventConcurrentLoginMode.Disabled.ToString();
        if (!Enum.TryParse<PreventConcurrentLoginMode>(modeText, ignoreCase: true, out var mode))
        {
            Logger.LogWarning(
                "Invalid {SettingName} value '{Value}'; falling back to Disabled.",
                AbpAdminSettings.Account.PreventConcurrentLoginMode, modeText);
            return;
        }

        if (mode == PreventConcurrentLoginMode.Disabled)
        {
            return;
        }

        var queryable = await _sessionQueryable.GetQueryableAsync();
        var staleSessions = queryable.Where(x =>
            x.UserId == session.UserId &&
            x.Id != session.Id &&
            x.SignedIn < session.SignedIn);
        if (mode == PreventConcurrentLoginMode.LogoutFromSameTypeDevices)
        {
            staleSessions = staleSessions.Where(x => x.Device == session.Device);
        }

        var stale = await _asyncExecuter.ToListAsync(staleSessions);
        await RevokeManyCoreAsync(stale);
    }

    public virtual async Task TouchIfStaleAsync(IdentitySession session)
    {
        var now = Clock.Now;
        if (session.LastAccessed.HasValue && now - session.LastAccessed.Value < TouchMinInterval)
        {
            return;
        }

        session.UpdateLastAccessedTime(now);
        await _sessionRepository.UpdateAsync(session);
    }

    public virtual async Task RevokeAsync(Guid id)
    {
        var session = await _sessionRepository.FindAsync(id);
        if (session == null)
        {
            return;
        }

        await RevokeManyCoreAsync([session]);
    }

    protected virtual async Task RevokeManyCoreAsync(IReadOnlyCollection<IdentitySession> sessions)
    {
        if (sessions.Count == 0)
        {
            return;
        }

        await _sessionRepository.DeleteManyAsync(sessions);
        foreach (var key in sessions.Select(x => (x.UserId, x.TenantId)).Distinct())
        {
            await _dynamicClaimsCache.ClearAsync(key.UserId, key.TenantId);
        }
    }

    public virtual async Task RevokeAllForUserAsync(Guid userId)
    {
        var queryable = await _sessionQueryable.GetQueryableAsync();
        var sessions = await _asyncExecuter.ToListAsync(queryable.Where(x => x.UserId == userId));
        await RevokeManyCoreAsync(sessions);
    }

    [UnitOfWork]
    public virtual async Task CleanupInactiveAsync(TimeSpan inactiveTimeSpan)
    {
        if (inactiveTimeSpan <= TimeSpan.Zero)
        {
            return;
        }

        var threshold = Clock.Now.Subtract(inactiveTimeSpan);

        const int batchSize = 500;
        while (true)
        {
            using (LazyServiceProvider.LazyGetRequiredService<IDataFilter>().Disable<IMultiTenant>())
            {
                var queryable = await _sessionQueryable.GetQueryableAsync();
                var batch = await _asyncExecuter.ToListAsync(
                    queryable
                        .Where(x => (x.LastAccessed ?? x.SignedIn) < threshold)
                        .OrderBy(x => x.Id)
                        .Take(batchSize));

                if (batch.Count == 0)
                {
                    break;
                }

                await RevokeManyCoreAsync(batch);
            }

            var currentUnitOfWork = LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>().Current;
            if (currentUnitOfWork == null)
            {
                Logger.LogWarning(
                    "CleanupInactiveAsync is running without an ambient unit of work; " +
                    "deletions cannot be flushed and the batch loop is aborted to avoid an infinite loop.");
                break;
            }

            await currentUnitOfWork.SaveChangesAsync();
        }
    }
}
