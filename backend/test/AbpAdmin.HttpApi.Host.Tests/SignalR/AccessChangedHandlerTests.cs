using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AbpAdmin.DataScopes;
using AbpAdmin.RealTime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.SignalR;

public class AccessChangedHandlerTests
{
    private readonly IHubClients _clients = Substitute.For<IHubClients>();
    private readonly IClientProxy _recipient = Substitute.For<IClientProxy>();

    [Theory]
    [InlineData(DataScopePurposeEnum.Business)]
    [InlineData(DataScopePurposeEnum.Employees)]
    public async Task Scope_notification_only_follows_a_successful_commit(DataScopePurposeEnum purpose)
    {
        await using var services = await BuildServices();
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        var change = new EntityUpdatedEventData<RoleDataScope>(
            new RoleDataScope(Guid.NewGuid(), "staff", DataScopeTypeEnum.SelfOnly, purpose: purpose));
        var handler = services.GetRequiredService<AccessChangedHandler>();
        using (var canceled = units.Begin(requiresNew: true))
        {
            await handler.HandleEventAsync(change);
            await canceled.RollbackAsync();
        }
        using var work = units.Begin(requiresNew: true);
        await handler.HandleEventAsync(change);
        await AssertNotifications(0);
        await work.CompleteAsync();
        await AssertNotifications(1);
    }

    [Fact]
    public async Task Commit_coalesces_role_changes_by_tenant_and_includes_scope_only_changes()
    {
        await using var services = await BuildServices();
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var handler = services.GetRequiredService<AccessChangedHandler>();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await handler.HandleEventAsync(new EntityCreatedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Users", "R", "Staff", first)));
        await services.GetRequiredService<AccessChangedHandler>().HandleEventAsync(new EntityDeletedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Users.Create", "R", "STAFF", first)));
        await handler.HandleEventAsync(new EntityUpdatedEventData<RoleDataScope>(
            new RoleDataScope(Guid.NewGuid(), "staff", DataScopeTypeEnum.SelfOnly, second)));
        await handler.HandleEventAsync(new EntityDeletedEventData<RoleDataScope>(
            new RoleDataScope(Guid.NewGuid(), "staff", DataScopeTypeEnum.CurrentOu, second, DataScopePurposeEnum.Employees)));
        await handler.HandleEventAsync(new EntityUpdatedEventData<RoleDataScope>(
            new RoleDataScope(Guid.NewGuid(), "staff", DataScopeTypeEnum.CurrentOu)));

        _clients.ReceivedCalls().ShouldBeEmpty();
        await work.CompleteAsync();
        _clients.Received(1).Group(SignalRGroups.Role(first, "staff"));
        _clients.Received(1).Group(SignalRGroups.Role(second, "staff"));
        _clients.Received(1).Group(SignalRGroups.Role(null, "staff"));
        await AssertNotifications(3);
    }

    [Fact]
    public async Task Membership_and_direct_permissions_notify_only_affected_users_and_skip_client_grants()
    {
        await using var services = await BuildServices();
        using var work = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var handler = services.GetRequiredService<AccessChangedHandler>();
        var user = new IdentityUser(Guid.NewGuid(), "staff", "staff@example.invalid");
        user.AddRole(Guid.NewGuid());
        var direct = Guid.NewGuid();

        await handler.HandleEventAsync(new EntityDeletedEventData<IdentityUserRole>(user.Roles.Single()));
        await handler.HandleEventAsync(new EntityDeletedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Roles", "U", direct.ToString())));
        await handler.HandleEventAsync(new EntityCreatedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Users", "U", direct.ToString())));
        await handler.HandleEventAsync(new EntityCreatedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Users", "C", "test-client")));

        _clients.ReceivedCalls().ShouldBeEmpty();
        await work.CompleteAsync();
        _clients.Received(1).User(user.Id.ToString());
        _clients.Received(1).User(direct.ToString());
        await AssertNotifications(2);
    }

    [Fact]
    public async Task Rollback_sends_nothing_and_a_later_transport_failure_does_not_fail_commit()
    {
        await using var services = await BuildServices();
        var units = services.GetRequiredService<IUnitOfWorkManager>();
        var handler = services.GetRequiredService<AccessChangedHandler>();
        var change = new EntityDeletedEventData<PermissionGrant>(
            new PermissionGrant(Guid.NewGuid(), "AbpIdentity.Users", "R", "staff"));
        using (var canceled = units.Begin(requiresNew: true))
        {
            await handler.HandleEventAsync(change);
            await canceled.RollbackAsync();
        }
        _clients.ReceivedCalls().ShouldBeEmpty();
        _recipient.SendCoreAsync(RealTimeMessageNames.AccessChanged, Arg.Any<object?[]>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("Simulated SignalR failure.")));

        using var committed = units.Begin(requiresNew: true);
        await handler.HandleEventAsync(change);
        await committed.CompleteAsync();
        committed.IsCompleted.ShouldBeTrue();
        await AssertNotifications(1);
    }

    private async Task<ServiceProvider> BuildServices()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync([new("SignalR:Enabled", "true")]);
        var hub = Substitute.For<IHubContext<NotificationHub>>();
        hub.Clients.Returns(_clients);
        _clients.Group(Arg.Any<string>()).Returns(_recipient);
        _clients.User(Arg.Any<string>()).Returns(_recipient);
        services.AddSingleton(hub);
        return services.BuildServiceProvider();
    }

    private async Task AssertNotifications(int count)
    {
        _clients.ReceivedCalls().Count().ShouldBe(count);
        await _recipient.Received(count).SendCoreAsync(RealTimeMessageNames.AccessChanged,
            Arg.Is<object?[]>(payload => payload.Length == 0), Arg.Any<CancellationToken>());
    }
}
