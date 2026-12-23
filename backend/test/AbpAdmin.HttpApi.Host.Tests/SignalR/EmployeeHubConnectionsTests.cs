using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;
using Volo.Abp.Security.Claims;
using Xunit;

namespace AbpAdmin.SignalR;

public class EmployeeHubConnectionsTests
{
    private readonly EmployeeHubConnections _connections = new();

    [Fact]
    public async Task Delayed_hint_only_rechecks_the_changed_tenant_employee_including_switch_sources()
    {
        var original = Ticket(Guid.NewGuid());
        var direct = await ConnectAsync(original);
        var switched = await ConnectAsync(Ticket(null), original);
        var current = Ticket(original.TenantId) with { Key = new(original.Key.UserId, Guid.NewGuid(), "new") };
        var readmitted = await ConnectAsync(current);
        var peer = await ConnectAsync(Ticket(original.TenantId));
        var anotherTenant = await ConnectAsync(original with { TenantId = null });
        var change = new EmployeeChange(original.TenantId, original.Key.UserId);
        var requests = new List<(Guid? Tenant, EmployeeTicketKey[] Keys)>();

        await _connections.RecheckAsync((tenant, keys, _) =>
        {
            requests.Add((tenant, keys));
            return Task.FromResult<HashSet<EmployeeTicketKey>>([current.Key]);
        }, NullLogger.Instance, TimeSpan.FromSeconds(2), CancellationToken.None, change);

        var request = requests.ShouldHaveSingleItem();
        request.Tenant.ShouldBe(original.TenantId);
        request.Keys.Length.ShouldBe(2);
        request.Keys.ShouldContain(original.Key);
        request.Keys.ShouldContain(current.Key);
        direct.Received(1).Abort();
        switched.Received(1).Abort();
        readmitted.DidNotReceive().Abort();
        peer.DidNotReceive().Abort();
        anotherTenant.DidNotReceive().Abort();
    }

    [Fact]
    public async Task Hint_for_an_employee_without_local_connections_does_not_query_or_close_other_users()
    {
        var peer = await ConnectAsync(Ticket(null));
        var queried = false;
        await _connections.RecheckAsync((_, _, _) =>
        {
            queried = true;
            return Task.FromResult<HashSet<EmployeeTicketKey>>([]);
        }, NullLogger.Instance, TimeSpan.FromSeconds(2), CancellationToken.None, new EmployeeChange(null, Guid.NewGuid()));
        queried.ShouldBeFalse();
        peer.DidNotReceive().Abort();
    }

    [Fact]
    public async Task Stalled_tenant_should_close_its_own_and_delegated_connections_but_not_verified_connections()
    {
        var origin = Ticket(Guid.NewGuid());
        var direct = await ConnectAsync(origin);
        var delegated = await ConnectAsync(Ticket(null), origin);
        var healthy = await ConnectAsync(Ticket(null));
        var stalled = new TaskCompletionSource<HashSet<EmployeeTicketKey>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken query = default;
        EmployeeTicketKey[]? requested = null;
        try
        {
            await CheckAsync((tenant, keys, token) =>
            {
                if (tenant != origin.TenantId) return Task.FromResult<HashSet<EmployeeTicketKey>>([.. keys]);
                query = token;
                requested = keys;
                return stalled.Task;
            });
            query.IsCancellationRequested.ShouldBeTrue();
            requested.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(origin.Key);
            direct.Received(1).Abort();
            delegated.Received(1).Abort();
            healthy.DidNotReceive().Abort();
        }
        finally
        {
            stalled.TrySetResult([origin.Key]);
        }
    }

    [Fact]
    public async Task Successive_rounds_should_bound_queries_when_the_driver_ignores_cancellation()
    {
        var callers = new List<HubCallerContext>();
        for (var index = 0; index < 6; index++)
            callers.Add(await ConnectAsync(Ticket(Guid.NewGuid())));
        var stalled = new TaskCompletionSource<HashSet<EmployeeTicketKey>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        Task<HashSet<EmployeeTicketKey>> Query(Guid? tenant, EmployeeTicketKey[] keys, CancellationToken token)
        {
            Interlocked.Increment(ref started);
            return stalled.Task;
        }
        try
        {
            await CheckAsync(Query);
            foreach (var caller in callers) caller.Received(1).Abort();
            var next = await ConnectAsync(Ticket(null));
            await CheckAsync(Query);
            next.Received(1).Abort();
            started.ShouldBe(4);
        }
        finally
        {
            stalled.TrySetException(new TimeoutException());
        }
    }

    [Fact]
    public async Task Missing_session_or_failed_lookup_should_disconnect_only_unverified_callers()
    {
        var active = Ticket(null);
        var valid = await ConnectAsync(active);
        var expired = await ConnectAsync(Ticket(null));
        var failed = await ConnectAsync(Ticket(Guid.NewGuid()));
        await CheckAsync((tenant, _, _) => tenant == null
            ? Task.FromResult<HashSet<EmployeeTicketKey>>([active.Key])
            : throw new InvalidOperationException("Tenant unavailable"));
        valid.DidNotReceive().Abort();
        expired.Received(1).Abort();
        failed.Received(1).Abort();
    }

    private Task CheckAsync(Func<Guid?, EmployeeTicketKey[], CancellationToken, Task<HashSet<EmployeeTicketKey>>> query) =>
        _connections.RecheckAsync(query, NullLogger.Instance, TimeSpan.FromMilliseconds(250), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

    private static EmployeeTicket.Reference Ticket(Guid? tenant) =>
        new(tenant, new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid().ToString("N")));

    private async Task<HubCallerContext> ConnectAsync(EmployeeTicket.Reference ticket, EmployeeTicket.Reference? source = null)
    {
        var identity = new ClaimsIdentity("Test");
        identity.AddClaim(new Claim(AbpClaimTypes.UserId, ticket.Key.UserId.ToString()));
        identity.AddClaim(new Claim(AbpClaimTypes.SessionId, ticket.Key.SessionId!));
        identity.AddClaim(new Claim(EmployeeRegistry.VersionClaim, ticket.Key.Version.ToString("N")));
        if (ticket.TenantId.HasValue)
            identity.AddClaim(new Claim(AbpClaimTypes.TenantId, ticket.TenantId.Value.ToString()));
        if (source.HasValue)
            identity.AddClaim(new Claim(EmployeeRegistry.SourceClaim, source.Value.Encode()));
        var caller = Substitute.For<HubCallerContext>();
        caller.User.Returns(new ClaimsPrincipal(identity));
        caller.ConnectionId.Returns(Guid.NewGuid().ToString("N"));
        var context = new HubLifetimeContext(caller, Substitute.For<IServiceProvider>(), new NotificationHub());
        await _connections.OnConnectedAsync(context, _ => Task.CompletedTask);
        caller.DidNotReceive().Abort();
        return caller;
    }
}
