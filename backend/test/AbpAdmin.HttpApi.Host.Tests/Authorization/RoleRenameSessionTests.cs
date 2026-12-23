using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Identity;
using AbpAdmin.RealTime;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Volo.Abp.Identity;
using Volo.Abp.Domain.Entities.Events;
using Volo.Abp.Uow;
using Xunit;

namespace AbpAdmin.Authorization;

public class RoleRenameSessionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Post_commit_lookup_retries_and_refreshes_known_members_even_when_unavailable(bool recovers)
    {
        var rename = new IdentityRoleNameChangedEto { Id = Guid.NewGuid(), OldName = "old", Name = "new" };
        var member = Guid.NewGuid();
        var users = Substitute.For<IIdentityUserRepository>();
        users.GetUserIdListByRoleIdAsync(rename.Id).Returns(new List<Guid> { member });
        var units = Substitute.For<IOrganizationUnitRepository>();
        var attempts = 0;
        units.GetListByRoleIdAsync(rename.Id).Returns(_ =>
            ++attempts == 2 && recovers ? Task.FromResult(new List<OrganizationUnit>())
                : Task.FromException<List<OrganizationUnit>>(new InvalidOperationException("simulated failure")));
        var notifier = Substitute.For<IRealTimeNotifier>();
        var services = await HostUnderTest.CreateServiceCollectionAsync([new("Redis:IsEnabled", "false")]);
        services.AddSingleton(users);
        services.AddSingleton(units);
        services.AddSingleton(notifier);
        await using var provider = services.BuildServiceProvider();
        using var work = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        await provider.GetRequiredService<RoleRenamedClaimsCacheHandler>().HandleEventAsync(rename);
        await work.CompleteAsync();
        work.IsCompleted.ShouldBeTrue();
        attempts.ShouldBe(2);
        await notifier.Received(1).NotifyUsersAsync(Arg.Is<IEnumerable<Guid>>(ids => ids.Single() == member),
            Arg.Is<RealTimeMessage>(message => message.Name == RealTimeMessageNames.AccessChanged));
    }

    [Fact]
    public async Task Department_changes_refresh_members_once_after_commit_and_not_on_rollback()
    {
        var notifier = Substitute.For<IRealTimeNotifier>();
        var registrations = await HostUnderTest.CreateServiceCollectionAsync([new("Redis:IsEnabled", "false")]);
        registrations.AddSingleton(notifier);
        await using var provider = registrations.BuildServiceProvider();
        var work = provider.GetRequiredService<IUnitOfWorkManager>();
        var handler = provider.GetRequiredService<DepartmentRoleSessionHandler>();
        var tenantId = Guid.NewGuid();
        var member = new IdentityUserOrganizationUnit(Guid.NewGuid(), Guid.NewGuid(), tenantId);
        using (var canceled = work.Begin(requiresNew: true, isTransactional: true))
        {
            await handler.HandleEventAsync(new EntityDeletedEventData<IdentityUserOrganizationUnit>(member));
            await canceled.RollbackAsync();
        }
        using var committed = work.Begin(requiresNew: true, isTransactional: true);
        await handler.HandleEventAsync(new EntityDeletedEventData<IdentityUserOrganizationUnit>(member));
        await handler.HandleEventAsync(new EntityCreatedEventData<IdentityUserOrganizationUnit>(
            new IdentityUserOrganizationUnit(member.UserId, Guid.NewGuid(), tenantId)));
        notifier.ReceivedCalls().ShouldBeEmpty();
        await committed.CompleteAsync();
        await notifier.Received(1).NotifyTenantAsync(tenantId, Arg.Is<RealTimeMessage>(message =>
            message.Name == RealTimeMessageNames.EmployeeDirectoryChanged && message.Payload == null));
        notifier.ReceivedCalls().Count().ShouldBe(2);
        await notifier.Received(1).NotifyUsersAsync(
            Arg.Is<IEnumerable<Guid>>(ids => ids.Single() == member.UserId),
            Arg.Is<RealTimeMessage>(message => message.Name == RealTimeMessageNames.AccessChanged));
    }

    [Fact]
    public async Task Moving_a_subtree_refreshes_the_directory_without_reissuing_user_roles()
    {
        var notifier = Substitute.For<IRealTimeNotifier>();
        var registrations = await HostUnderTest.CreateServiceCollectionAsync([new("Redis:IsEnabled", "false")]);
        registrations.AddSingleton(notifier);
        await using var provider = registrations.BuildServiceProvider();
        using var work = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
        var handler = provider.GetRequiredService<DepartmentRoleSessionHandler>();
        foreach (var name in new[] { "team", "child" })
            await handler.HandleEventAsync(new EntityUpdatedEventData<OrganizationUnit>(new OrganizationUnit(Guid.NewGuid(), name)));
        notifier.ReceivedCalls().ShouldBeEmpty();
        await work.CompleteAsync();
        await notifier.Received(1).NotifyTenantAsync(null, Arg.Is<RealTimeMessage>(message =>
            message.Name == RealTimeMessageNames.EmployeeDirectoryChanged && message.Payload == null));
        notifier.ReceivedCalls().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Rename_notifies_members_only_after_the_outer_transaction_commits()
    {
        var rename = new IdentityRoleNameChangedEto { Id = Guid.NewGuid(), OldName = "staff", Name = "team" };
        var member = Guid.NewGuid();
        var users = Substitute.For<IIdentityUserRepository>();
        users.GetUserIdListByRoleIdAsync(rename.Id).Returns(new List<Guid> { member });
        var departments = Substitute.For<IOrganizationUnitRepository>();
        departments.GetListByRoleIdAsync(rename.Id).Returns(new List<OrganizationUnit>());
        var notifier = Substitute.For<IRealTimeNotifier>();
        var services = await HostUnderTest.CreateServiceCollectionAsync([new("Redis:IsEnabled", "false")]);
        services.AddSingleton(users);
        services.AddSingleton(departments);
        services.AddSingleton(notifier);
        await using var provider = services.BuildServiceProvider();
        var work = provider.GetRequiredService<IUnitOfWorkManager>();
        var handler = provider.GetRequiredService<RoleRenamedClaimsCacheHandler>();

        using (var canceled = work.Begin(requiresNew: true, isTransactional: true))
        {
            await handler.HandleEventAsync(rename);
            await canceled.RollbackAsync();
        }
        notifier.ReceivedCalls().ShouldBeEmpty();
        using var committed = work.Begin(requiresNew: true, isTransactional: true);
        await handler.HandleEventAsync(rename);
        await users.DidNotReceive().GetUserIdListByRoleIdAsync(rename.Id);
        notifier.ReceivedCalls().ShouldBeEmpty();
        await committed.CompleteAsync();
        await notifier.DidNotReceiveWithAnyArgs().NotifyTenantAsync(default, default!);
        await notifier.Received(1).NotifyUsersAsync(
            Arg.Is<IEnumerable<Guid>>(ids => ids.Single() == member),
            Arg.Is<RealTimeMessage>(message => message.Name == RealTimeMessageNames.AccessChanged));
    }
}
