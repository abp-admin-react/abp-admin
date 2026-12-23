using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.Modules;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace AbpAdmin.SignalR;

internal readonly record struct EmployeeChange(Guid? TenantId, Guid UserId);

/// <summary>记录两个员工 Hub 的已连接会话。已建立的 WebSocket 不会再次经过 HTTP 认证中间件。</summary>
public sealed class EmployeeHubConnections : IHubFilter
{
    private sealed record Connection(EmployeeTicket.Reference Subject, EmployeeTicket.Reference? Source, HubCallerContext Caller)
    {
        public EmployeeTicket.Reference[] References => Source is { } origin ? [Subject, origin] : [Subject];
    }
    private readonly ConcurrentDictionary<string, Connection> _active = new();
    private readonly SemaphoreSlim _checks = new(4, 4);

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        if (context.Hub is not (NotificationHub or ChainStatusHub))
        {
            await next(context);
            return;
        }
        var caller = context.Context;
        var user = caller.User;
        if (user == null || EmployeeTicket.Read(user) is not { } ticket)
        {
            caller.Abort();
            return;
        }

        var source = EmployeeTicket.Reference.Parse(user.FindFirst(EmployeeRegistry.SourceClaim)?.Value);
        _active[caller.ConnectionId] = new(ticket, source, caller);
        try
        {
            await next(context);
        }
        catch
        {
            _active.TryRemove(caller.ConnectionId, out _);
            throw;
        }
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? error,
        Func<HubLifetimeContext, Exception?, Task> next)
    {
        _active.TryRemove(context.Context.ConnectionId, out _);
        return next(context, error);
    }

    internal void RemoveStale(EmployeeAccess employee)
    {
        foreach (var item in _active.Values)
            if (item.References.Any(r => r.TenantId == employee.TenantId && r.Key.UserId == employee.Id &&
                (!employee.IsEnabled || r.Key.Version != employee.SessionVersion)))
                item.Caller.Abort();
    }

    internal async Task RecheckAsync(
        Func<Guid?, EmployeeTicketKey[], CancellationToken, Task<HashSet<EmployeeTicketKey>>> lookup,
        ILogger logger, TimeSpan timeout, CancellationToken cancellation, EmployeeChange? change = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(timeout);
        var token = deadline.Token;
        var groups = _active.Values.SelectMany(c => c.References.Select(r => (r.TenantId, r.Key, c.Caller)))
            .Where(item => change == null ||
                (item.TenantId == change.Value.TenantId && item.Key.UserId == change.Value.UserId))
            .GroupBy(item => item.TenantId);
        await Task.WhenAll(groups.Select(async group =>
        {
            HashSet<EmployeeTicketKey> active;
            try
            {
                var keys = group.Select(c => c.Key).Distinct().ToArray();
                await _checks.WaitAsync(token);
                active = await QueryAsync(group.Key, keys).WaitAsync(token);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                logger.LogWarning("员工实时连接资格复核超时，断开本次未验证的连接。Tenant={Tenant}", group.Key);
                active = [];
            }
            foreach (var item in group)
                if (!active.Contains(item.Key)) item.Caller.Abort();
        }));

        async Task<HashSet<EmployeeTicketKey>> QueryAsync(Guid? tenant, EmployeeTicketKey[] keys)
        {
            try
            {
                return await lookup(tenant, keys, token);
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    logger.LogWarning(ex, "员工实时连接资格复核失败，断开本次未验证的连接。Tenant={Tenant}", tenant);
                return [];
            }
            finally
            {
                _checks.Release();
            }
        }
    }
}

/// <summary>提交后通知各节点复核受影响的员工。独立的定时复核覆盖漏信、会话吊销和建连竞态。</summary>
public sealed class EmployeeHubMonitor(EmployeeHubConnections connections, IServiceScopeFactory scopes,
    ILogger<EmployeeHubMonitor> logger, IHostEnvironment environment, IConfiguration configuration,
    SharedRedisConnection? redis = null) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly RedisChannel _channel = RedisChannel.Literal(
        $"AbpAdmin:EmployeeAccess:{environment.EnvironmentName}:{AbpAdminHttpApiHostModule.GetInstanceDiscriminator(configuration)}");

    internal async Task OnCommittedAsync(EmployeeAccess employee)
    {
        connections.RemoveStale(employee);
        if (redis == null || employee.IsEnabled) return;
        try
        {
            var message = new EmployeeChange(employee.TenantId, employee.Id);
            await redis.GetDatabase().PublishAsync(_channel, JsonSerializer.Serialize(message));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "准入已撤销，跨节点通知失败，由定时复核断开失效连接。");
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(PollAsync(stoppingToken), SubscribeAsync(stoppingToken));

    private async Task PollAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await connections.RecheckAsync(LookupAsync, logger, Timeout, stoppingToken);
    }

    private async Task SubscribeAsync(CancellationToken stoppingToken)
    {
        if (redis == null) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(redis.GetDatabase().Multiplexer.GetSubscriber(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "员工准入订阅失败，稍后重试。定时复核保持运行。");
                await Task.Delay(Interval, stoppingToken);
            }
        }
    }

    private async Task ListenAsync(ISubscriber subscriber, CancellationToken token)
    {
        try
        {
            var queue = await subscriber.SubscribeAsync(_channel);
            queue.OnMessage(async item =>
            {
                EmployeeChange change;
                try { change = JsonSerializer.Deserialize<EmployeeChange>(item.Message.ToString()); }
                catch (JsonException)
                {
                    logger.LogWarning("忽略无效的员工准入通知。");
                    return;
                }
                await connections.RecheckAsync(LookupAsync, logger, Timeout, token, change);
            });

            do { await Task.Delay(Interval, token); }
            while (subscriber.SubscribedEndpoint(_channel) != null);
        }
        finally
        {
            await subscriber.UnsubscribeAsync(_channel, flags: CommandFlags.FireAndForget);
        }
    }

    private async Task<HashSet<EmployeeTicketKey>> LookupAsync(Guid? tenant, EmployeeTicketKey[] keys, CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<EmployeeRegistry>();
        return await registry.FindActiveTicketsAsync(tenant, keys, token);
    }
}
